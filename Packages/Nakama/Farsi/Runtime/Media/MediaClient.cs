using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NakamaFarsi.Sdk.Media
{
    public sealed class MediaOptions
    {
        public string Root { get; set; }

        public string Platform { get; set; }

        public string AppVersion { get; set; }

        public bool SkipServerWhileFresh { get; set; }

        public bool DownloadFiles { get; set; } = true;

        public bool VerifySha256 { get; set; } = true;

        public int DownloadTimeoutSeconds { get; set; } = 120;

        public long MaxCacheBytes { get; set; }

        public bool ContentOfflineFallback { get; set; } = true;

        public int MaxPendingViews { get; set; } = 200;

        public int MaxKnownContents { get; set; } = 200;

        public static string DefaultRoot()
        {
            var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(baseDir))
            {
                baseDir = Path.GetTempPath();
            }

            return Path.Combine(baseDir, "NakamaMedia");
        }
    }

    public sealed class MediaClient
    {
        public const string ContentRpc = "publication_content_get";
        public const string CollectionRpc = "publication_collection_get";
        public const string CollectionItemRpc = "publication_collection_item";
        public const string CollectionsRpc = "publication_collections";
        public const string ViewRpc = "publication_content_view";
        public const string ClickRpc = "publication_content_click";
        public const int MaxViewsPerCall = 20;

        private readonly IRpcCaller _rpc;
        private readonly Dictionary<string, Task<string>> _downloads = new Dictionary<string, Task<string>>(StringComparer.Ordinal);
        private readonly SemaphoreSlim _views = new SemaphoreSlim(1, 1);
        private readonly object _randomGate = new object();

        public MediaClient(
            IRpcCaller rpc,
            MediaOptions options = null,
            IMediaStorage storage = null,
            IMediaDownloader downloader = null,
            IClock clock = null,
            IMainThreadDispatcher dispatcher = null,
            string serverBaseUrl = null)
        {
            _rpc = rpc ?? throw new ArgumentNullException(nameof(rpc));
            Options = options ?? new MediaOptions();
            Storage = storage ?? new FileMediaStorage(string.IsNullOrEmpty(Options.Root) ? MediaOptions.DefaultRoot() : Options.Root);
            Cache = new MediaCache(Storage);
            Downloader = downloader ?? new HttpClientMediaDownloader();
            Clock = clock ?? SystemClock.Instance;
            Dispatcher = dispatcher ?? ImmediateDispatcher.Instance;
            ServerBaseUrl = serverBaseUrl;
        }

        public MediaOptions Options { get; }

        public IMediaStorage Storage { get; }

        public MediaCache Cache { get; }

        public IMediaDownloader Downloader { get; set; }

        public IClock Clock { get; }

        public IMainThreadDispatcher Dispatcher { get; }

        public string ServerBaseUrl { get; set; }

        public Random Random { get; set; } = new Random();

        public string ResolveUrl(string url) => MediaRules.ResolveUrl(ServerBaseUrl, url);

        public string ResolveUrl(ContentFile file) => file == null ? null : ResolveUrl(file.Url);

        public Task<ContentResult> GetContentAsync(string contentId, string sizeClass = null, CancellationToken ct = default)
        {
            Require(contentId, "contentId");
            return GetContentCore(contentId, null, sizeClass, false, ct);
        }

        public Task<ContentResult> GetContentByTitleAsync(string title, string sizeClass = null, CancellationToken ct = default)
        {
            Require(title, "title");
            return GetContentCore(null, title, sizeClass, false, ct);
        }

        private async Task<ContentResult> GetContentCore(string contentId, string title, string sizeClass, bool full, CancellationToken ct)
        {
            var byTitle = string.IsNullOrEmpty(contentId);
            var cached = byTitle ? Cache.GetContentByTitle(title) : Cache.GetContent(contentId);
            var body = Body();
            if (byTitle)
            {
                body["title"] = title;
            }
            else
            {
                body["contentId"] = contentId;
            }

            if (!full && cached?.Content != null)
            {
                body["knownVersion"] = cached.Content.Version;
            }

            ContentAnswer answer;
            try
            {
                answer = await Call<ContentAnswer>(ContentRpc, body, true, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                if (cached?.Content == null || !Options.ContentOfflineFallback)
                {
                    throw;
                }

                return await ContentResultFor(cached.Content, sizeClass, ContentSource.OfflineCache, ct).ConfigureAwait(false);
            }
            catch (ApiException e) when (e.Error.Code == ContentErrorCodes.ContentNotAvailable)
            {
                if (byTitle)
                {
                    Cache.ForgetContentByTitle(title);
                }
                else
                {
                    Cache.ForgetContent(contentId);
                }

                throw;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty content answer"));
            }

            MediaContent content;
            ContentSource source;
            if (answer.Unchanged)
            {
                if (cached?.Content == null)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged answer without a cached content"));
                    }

                    return await GetContentCore(contentId, title, sizeClass, true, ct).ConfigureAwait(false);
                }

                content = cached.Content;
                source = ContentSource.ServerUnchanged;
            }
            else
            {
                content = answer.Content ?? throw new ApiException(ApiError.InvalidResponse("content answer without content"));
                content.ContentId = content.ContentId ?? answer.ContentId ?? contentId;
                content.Title = content.Title ?? answer.Title ?? title;
                source = ContentSource.Server;
            }

            Cache.PutContent(new CachedContent { Content = content, SavedAt = Now() });
            return await ContentResultFor(content, sizeClass, source, ct).ConfigureAwait(false);
        }

        private async Task<ContentResult> ContentResultFor(MediaContent content, string sizeClass, ContentSource source, CancellationToken ct)
        {
            var file = MediaRules.FileFor(content, sizeClass);
            var result = new ContentResult { Content = content, File = file, FileUrl = ResolveUrl(file), Source = source };
            result.LocalPath = await LocalFile(file, source, e => result.FileError = e, ct).ConfigureAwait(false);
            return result;
        }

        public Task<CollectionResult> GetCollectionAsync(string collectionId, CancellationToken ct = default) =>
            GetCollectionCore(collectionId, false, ct);

        private async Task<CollectionResult> GetCollectionCore(string collectionId, bool full, CancellationToken ct)
        {
            Require(collectionId, "collectionId");
            var cached = Cache.GetCollection(collectionId);
            if (!full && cached != null && MediaRules.CanSkipServer(cached.Collection, FromUnix(cached.SavedAt), Clock.UtcNow, Options.SkipServerWhileFresh))
            {
                return new CollectionResult { Collection = cached.Collection, Source = ContentSource.Cache };
            }

            var body = Body();
            body["collectionId"] = collectionId;
            body["knownVersion"] = full ? string.Empty : cached?.Collection?.Version ?? string.Empty;
            CollectionAnswer answer;
            try
            {
                answer = await Call<CollectionAnswer>(CollectionRpc, body, true, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                var policy = PolicyOf(collectionId, cached);
                if (policy == ContentOfflinePolicy.ForceOnline)
                {
                    throw Offline(collectionId, e);
                }

                if (cached?.Collection == null || !MediaRules.CanServeOffline(policy))
                {
                    throw;
                }

                return new CollectionResult { Collection = cached.Collection, Source = ContentSource.OfflineCache };
            }
            catch (ApiException e) when (e.Error.Code == ContentErrorCodes.CollectionNotFound)
            {
                Cache.ForgetCollection(collectionId);
                throw;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty collection answer"));
            }

            ContentCollection collection;
            ContentSource source;
            if (answer.Unchanged)
            {
                if (cached?.Collection == null)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged answer without a cached collection"));
                    }

                    return await GetCollectionCore(collectionId, true, ct).ConfigureAwait(false);
                }

                collection = cached.Collection;
                collection.Version = answer.Version ?? collection.Version;
                source = ContentSource.ServerUnchanged;
            }
            else
            {
                collection = answer.Collection ?? throw new ApiException(ApiError.InvalidResponse("collection answer without collection"));
                collection.CollectionId = collection.CollectionId ?? answer.CollectionId ?? collectionId;
                collection.Version = collection.Version ?? answer.Version;
                source = ContentSource.Server;
            }

            Cache.PutCollection(new CachedCollection { Collection = collection, SavedAt = Now(), LastShown = cached?.LastShown });
            return new CollectionResult { Collection = collection, Source = source };
        }

        public Task<CollectionItemResult> GetCollectionItemAsync(string collectionId, CollectionItemMode mode = null, CancellationToken ct = default) =>
            GetCollectionItemCore(collectionId, mode ?? CollectionItemMode.Default, false, ct);

        private async Task<CollectionItemResult> GetCollectionItemCore(string collectionId, CollectionItemMode mode, bool full, CancellationToken ct)
        {
            Require(collectionId, "collectionId");
            var cached = Cache.GetCollection(collectionId);
            if (!full && cached != null && MediaRules.CanSkipServer(cached.Collection, FromUnix(cached.SavedAt), Clock.UtcNow, Options.SkipServerWhileFresh))
            {
                return await LocalItem(cached, mode, ContentSource.Cache, ct).ConfigureAwait(false);
            }

            var body = Body();
            body["collectionId"] = collectionId;
            if (!string.IsNullOrEmpty(mode.Wire))
            {
                body["mode"] = mode.Wire;
            }

            if (mode.IsIndex)
            {
                body["index"] = mode.Index;
            }

            var known = full ? new Dictionary<string, long>() : Cache.KnownContents(collectionId, Options.MaxKnownContents);
            body["known"] = JObject.FromObject(known);
            ItemAnswer answer;
            try
            {
                answer = await Call<ItemAnswer>(CollectionItemRpc, body, false, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                var policy = PolicyOf(collectionId, cached);
                if (policy == ContentOfflinePolicy.ForceOnline)
                {
                    throw Offline(collectionId, e);
                }

                if (!MediaRules.CanServeOffline(policy))
                {
                    throw;
                }

                if (cached?.Collection != null)
                {
                    return await LocalItem(cached, mode, ContentSource.OfflineCache, ct).ConfigureAwait(false);
                }

                var pick = Cache.GetPick(collectionId);
                var last = pick?.ContentId == null ? null : Cache.FindContent(pick.ContentId, pick.ContentVersion, collectionId);
                if (last == null)
                {
                    throw;
                }

                return await ItemResult(collectionId, pick.CollectionVersion, mode.ToString(), -1, 0, last, null, ContentSource.OfflineCache, ct).ConfigureAwait(false);
            }
            catch (ApiException e) when (e.Error.Code == ContentErrorCodes.CollectionNotFound)
            {
                Cache.ForgetCollection(collectionId);
                throw;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty collection item answer"));
            }

            if (string.IsNullOrEmpty(answer.ContentId) && !string.IsNullOrEmpty(answer.Title))
            {
                answer.ContentId = Cache.ContentIdForTitle(answer.Title);
                if (string.IsNullOrEmpty(answer.ContentId) && answer.Unchanged && !full)
                {
                    return await GetCollectionItemCore(collectionId, mode, true, ct).ConfigureAwait(false);
                }
            }

            if (string.IsNullOrEmpty(answer.ContentId) && (string.IsNullOrEmpty(answer.Title) || answer.Content == null))
            {
                return new CollectionItemResult
                {
                    CollectionId = answer.CollectionId ?? collectionId,
                    CollectionVersion = answer.CollectionVersion,
                    Mode = answer.Mode,
                    Index = -1,
                    Count = answer.Count,
                    Source = ContentSource.Server,
                };
            }

            MediaContent content;
            ContentSource source;
            if (answer.Unchanged)
            {
                content = Cache.FindContent(answer.ContentId, answer.ContentVersion, collectionId);
                if (content == null)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged item that is not cached"));
                    }

                    return await GetCollectionItemCore(collectionId, mode, true, ct).ConfigureAwait(false);
                }

                source = ContentSource.ServerUnchanged;
            }
            else
            {
                content = answer.Content ?? throw new ApiException(ApiError.InvalidResponse("collection item answer without content"));
                content.ContentId = content.ContentId ?? answer.ContentId;
                content.Title = content.Title ?? answer.Title;
                source = ContentSource.Server;
            }

            Cache.PutContent(new CachedContent { Content = content, SavedAt = Now() });
            Cache.PutPick(new CachedCollectionPick
            {
                CollectionId = collectionId,
                ContentId = content.ContentId,
                ContentVersion = content.Version,
                CollectionVersion = answer.CollectionVersion,
                SavedAt = Now(),
            });
            if (cached != null)
            {
                cached.LastShown = content.ContentId;
                Cache.PutCollection(cached);
            }

            return await ItemResult(answer.CollectionId ?? collectionId, answer.CollectionVersion, answer.Mode, answer.Index, answer.Count, content, cached?.Collection?.SizeClass, source, ct).ConfigureAwait(false);
        }

        public async Task<CollectionItemResult> PickFromCollectionAsync(string collectionId, CollectionItemMode mode = null, CancellationToken ct = default)
        {
            var result = await GetCollectionAsync(collectionId, ct).ConfigureAwait(false);
            var cached = Cache.GetCollection(collectionId) ?? new CachedCollection { Collection = result.Collection, SavedAt = Now() };
            return await LocalItem(cached, mode ?? CollectionItemMode.Random, result.Source, ct).ConfigureAwait(false);
        }

        private async Task<CollectionItemResult> LocalItem(CachedCollection cached, CollectionItemMode mode, ContentSource source, CancellationToken ct)
        {
            var collection = cached.Collection;
            Func<MediaContent, bool> usable = null;
            if (source == ContentSource.OfflineCache)
            {
                usable = c => Cache.Has(MediaRules.FileFor(c, collection.SizeClass));
            }

            string pick;
            lock (_randomGate)
            {
                pick = MediaRules.LocalPick(collection, mode, cached.LastShown, Clock.UtcNow, usable, Random);
            }

            if (pick != null)
            {
                cached.LastShown = pick;
                Cache.PutCollection(cached);
            }

            var content = collection.Find(pick);
            var live = collection.Items?.Count(c => c != null && !MediaRules.IsExpired(c, Clock.UtcNow)) ?? 0;
            return await ItemResult(collection.CollectionId, collection.Version, mode.ToString(), MediaRules.IndexOf(collection, pick, Clock.UtcNow), live, content, collection.SizeClass, source, ct).ConfigureAwait(false);
        }

        private async Task<CollectionItemResult> ItemResult(string collectionId, string collectionVersion, string mode, int index, int count, MediaContent content, string sizeClass, ContentSource source, CancellationToken ct)
        {
            var file = MediaRules.FileFor(content, sizeClass);
            var result = new CollectionItemResult
            {
                CollectionId = collectionId,
                CollectionVersion = collectionVersion,
                Mode = mode,
                Index = content == null ? -1 : index,
                Count = count,
                Content = content,
                File = file,
                FileUrl = ResolveUrl(file),
                Source = source,
            };
            result.LocalPath = await LocalFile(file, source, e => result.FileError = e, ct).ConfigureAwait(false);
            return result;
        }

        public async Task<CollectionsResult> GetAllCollectionsAsync(CancellationToken ct = default)
        {
            var index = Cache.GetIndex();
            var body = Body();
            body["knownVersion"] = index?.Version ?? string.Empty;
            CollectionsAnswer answer;
            try
            {
                answer = await Call<CollectionsAnswer>(CollectionsRpc, body, true, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                if (index == null)
                {
                    throw;
                }

                return new CollectionsResult { Version = index.Version, Collections = index.Collections ?? new List<ContentCollectionInfo>(), Source = ContentSource.OfflineCache };
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty collections answer"));
            }

            if (answer.Unchanged && index != null)
            {
                index.SavedAt = Now();
                Cache.PutIndex(index);
                return new CollectionsResult { Version = answer.Version ?? index.Version, Collections = index.Collections ?? new List<ContentCollectionInfo>(), Source = ContentSource.ServerUnchanged };
            }

            if (answer.Unchanged)
            {
                body["knownVersion"] = string.Empty;
                answer = await Call<CollectionsAnswer>(CollectionsRpc, body, true, ct).ConfigureAwait(false);
                if (answer == null || answer.Unchanged)
                {
                    throw new ApiException(ApiError.InvalidResponse("unchanged answer without cached collections"));
                }
            }

            var list = (answer.Collections ?? new List<ContentCollectionInfo>()).Where(c => c?.CollectionId != null).ToList();
            var keep = new HashSet<string>(list.Select(c => c.CollectionId), StringComparer.Ordinal);
            foreach (var old in (index?.Collections ?? new List<ContentCollectionInfo>()).Where(c => c?.CollectionId != null && !keep.Contains(c.CollectionId)))
            {
                Cache.ForgetCollection(old.CollectionId);
            }

            Cache.PutIndex(new CachedCollectionIndex { Version = answer.Version, SavedAt = Now(), Collections = list });
            return new CollectionsResult { Version = answer.Version, Collections = list, Source = ContentSource.Server };
        }

        public Task<ContentViewReport> ReportViewAsync(string collectionId, string contentId, CancellationToken ct = default) =>
            ReportViewsAsync(new[] { new ContentViewItem(collectionId, contentId) }, ct);

        public Task<ContentViewReport> ReportViewByTitleAsync(string collectionId, string title, CancellationToken ct = default) =>
            ReportViewsAsync(new[] { ContentViewItem.ByTitle(collectionId, title) }, ct);

        public Task<ContentViewReport> FlushPendingViewsAsync(CancellationToken ct = default) =>
            ReportViewsAsync(Enumerable.Empty<ContentViewItem>(), ct);

        public async Task<ContentViewReport> ReportViewsAsync(IEnumerable<ContentViewItem> items, CancellationToken ct = default)
        {
            var fresh = (items ?? Enumerable.Empty<ContentViewItem>()).Where(i => i != null && i.HasReference).ToList();
            await _views.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var queue = Cache.GetPendingViews();
                queue.AddRange(fresh);
                var report = new ContentViewReport();
                var sent = 0;
                while (sent < queue.Count)
                {
                    var chunk = queue.Skip(sent).Take(MaxViewsPerCall).ToList();
                    var body = Body();
                    body["items"] = new JArray(chunk.Select(ViewJson));
                    try
                    {
                        var answer = await Call<ContentViewReport>(ViewRpc, body, false, ct).ConfigureAwait(false);
                        if (answer != null)
                        {
                            report.Counted.AddRange(answer.Counted ?? new List<ContentViewCounted>());
                            report.Skipped.AddRange(answer.Skipped ?? new List<ContentViewSkipped>());
                            report.Day = answer.Day ?? report.Day;
                        }
                    }
                    catch (Exception e) when (IsUnreachable(e, ct))
                    {
                        var left = queue.Skip(sent).ToList();
                        if (left.Count > Options.MaxPendingViews)
                        {
                            left = left.Skip(left.Count - Options.MaxPendingViews).ToList();
                        }

                        Cache.PutPendingViews(left);
                        report.Queued = left.Count;
                        return report;
                    }
                    catch (ApiException)
                    {
                        Cache.PutPendingViews(queue.Skip(sent + chunk.Count).ToList());
                        throw;
                    }

                    sent += chunk.Count;
                }

                Cache.PutPendingViews(null);
                return report;
            }
            finally
            {
                _views.Release();
            }
        }

        public Task<ContentClickResult> ReportClickAsync(string collectionId, string contentId, CancellationToken ct = default)
        {
            Require(contentId, "contentId");
            return ClickCore(collectionId, contentId, null, ct);
        }

        public Task<ContentClickResult> ReportClickByTitleAsync(string collectionId, string title, CancellationToken ct = default)
        {
            Require(title, "title");
            return ClickCore(collectionId, null, title, ct);
        }

        private async Task<ContentClickResult> ClickCore(string collectionId, string contentId, string title, CancellationToken ct)
        {
            var body = Body();
            body["collectionId"] = collectionId ?? string.Empty;
            if (string.IsNullOrEmpty(contentId))
            {
                body["title"] = title;
            }
            else
            {
                body["contentId"] = contentId;
            }

            return await Call<ContentClickResult>(ClickRpc, body, false, ct).ConfigureAwait(false) ?? new ContentClickResult { ContentId = contentId, Title = title };
        }

        private static JObject ViewJson(ContentViewItem item)
        {
            var json = new JObject { ["collectionId"] = item.CollectionId ?? string.Empty };
            if (string.IsNullOrEmpty(item.ContentId))
            {
                json["title"] = item.Title;
            }
            else
            {
                json["contentId"] = item.ContentId;
            }

            return json;
        }

        public bool HasFile(ContentFile file) => Cache.Has(file);

        public string LocalPath(ContentFile file) => Cache.LocalPathIfCached(file);

        public Task<string> EnsureFileAsync(ContentFile file, CancellationToken ct = default)
        {
            var name = MediaRules.FileName(file);
            if (name == null)
            {
                return Task.FromException<string>(new ApiException(ApiError.Invalid("file", "file has no sha256 and no url")));
            }

            if (Cache.Has(file))
            {
                return Task.FromResult(Storage.FullPath(name));
            }

            lock (_downloads)
            {
                if (_downloads.TryGetValue(name, out var running))
                {
                    return running;
                }

                var task = Download(file, name, ct);
                _downloads[name] = task;
                _ = task.ContinueWith(_ =>
                {
                    lock (_downloads)
                    {
                        _downloads.Remove(name);
                    }
                }, TaskScheduler.Default);
                return task;
            }
        }

        public ContentPruneResult PruneCache(long maxBytes = -1) => Cache.Prune(maxBytes < 0 ? Options.MaxCacheBytes : maxBytes);

        public void GetContent(string contentId, Action<ApiResult<ContentResult>> onComplete, string sizeClass = null) =>
            Deliver(GetContentAsync(contentId, sizeClass), onComplete);

        public void GetContentByTitle(string title, Action<ApiResult<ContentResult>> onComplete, string sizeClass = null) =>
            Deliver(GetContentByTitleAsync(title, sizeClass), onComplete);

        public void GetCollection(string collectionId, Action<ApiResult<CollectionResult>> onComplete) =>
            Deliver(GetCollectionAsync(collectionId), onComplete);

        public void GetCollectionItem(string collectionId, Action<ApiResult<CollectionItemResult>> onComplete, CollectionItemMode mode = null) =>
            Deliver(GetCollectionItemAsync(collectionId, mode), onComplete);

        public void PickFromCollection(string collectionId, Action<ApiResult<CollectionItemResult>> onComplete, CollectionItemMode mode = null) =>
            Deliver(PickFromCollectionAsync(collectionId, mode), onComplete);

        public void GetAllCollections(Action<ApiResult<CollectionsResult>> onComplete) =>
            Deliver(GetAllCollectionsAsync(), onComplete);

        public void ReportView(string collectionId, string contentId, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            Deliver(ReportViewAsync(collectionId, contentId), onComplete);

        public void ReportViewByTitle(string collectionId, string title, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            Deliver(ReportViewByTitleAsync(collectionId, title), onComplete);

        public void ReportViews(IEnumerable<ContentViewItem> items, Action<ApiResult<ContentViewReport>> onComplete = null) =>
            Deliver(ReportViewsAsync(items), onComplete);

        public void ReportClick(string collectionId, string contentId, Action<ApiResult<ContentClickResult>> onComplete = null) =>
            Deliver(ReportClickAsync(collectionId, contentId), onComplete);

        public void ReportClickByTitle(string collectionId, string title, Action<ApiResult<ContentClickResult>> onComplete = null) =>
            Deliver(ReportClickByTitleAsync(collectionId, title), onComplete);

        public void EnsureFile(ContentFile file, Action<ApiResult<string>> onComplete) =>
            Deliver(EnsureFileAsync(file), onComplete);

        public static bool IsUnreachable(Exception e, CancellationToken ct)
        {
            if (ct.IsCancellationRequested)
            {
                return false;
            }

            switch (e)
            {
                case ApiException api:
                    return api.Error.IsRetryable;
                case HttpRequestException _:
                case IOException _:
                case TimeoutException _:
                case OperationCanceledException _:
                    return true;
                default:
                    return false;
            }
        }

        private string PolicyOf(string collectionId, CachedCollection cached)
        {
            if (cached?.Collection != null)
            {
                return cached.Collection.OfflinePolicy;
            }

            return Cache.GetIndex()?.Collections?.FirstOrDefault(c => c?.CollectionId == collectionId)?.OfflinePolicy;
        }

        private async Task<string> LocalFile(ContentFile file, ContentSource source, Action<ApiError> failed, CancellationToken ct)
        {
            if (file == null)
            {
                return null;
            }

            var local = Cache.LocalPathIfCached(file);
            if (local != null || source == ContentSource.OfflineCache || !Options.DownloadFiles)
            {
                return local;
            }

            try
            {
                return await EnsureFileAsync(file, ct).ConfigureAwait(false);
            }
            catch (ApiException e)
            {
                failed?.Invoke(e.Error);
                return null;
            }
        }

        private async Task<string> Download(ContentFile file, string name, CancellationToken ct)
        {
            await Task.Yield();
            var url = ResolveUrl(file);
            if (string.IsNullOrEmpty(url))
            {
                throw new ApiException(ApiError.Invalid("file", "file has no url"));
            }

            if (Storage.Exists(name))
            {
                Storage.Delete(name);
            }

            var part = MediaCache.PartName(name);
            try
            {
                using (var target = Storage.Create(part))
                {
                    await Downloader.DownloadAsync(url, target, Options.DownloadTimeoutSeconds, ct).ConfigureAwait(false);
                }

                if (file.Bytes > 0 && Storage.Length(part) != file.Bytes)
                {
                    throw Corrupt(file, "size " + Storage.Length(part) + " != " + file.Bytes);
                }

                if (Options.VerifySha256 && MediaRules.IsSha256(file.Sha256))
                {
                    string actual;
                    using (var read = Storage.Open(part))
                    using (var sha = SHA256.Create())
                    {
                        actual = MediaRules.Hex(sha.ComputeHash(read));
                    }

                    if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase))
                    {
                        throw Corrupt(file, "sha256 " + actual);
                    }
                }

                Storage.Move(part, name);
                return Storage.FullPath(name);
            }
            catch (Exception e)
            {
                TryDelete(part);
                if (e is ApiException)
                {
                    throw;
                }

                if (e is OperationCanceledException && ct.IsCancellationRequested)
                {
                    throw;
                }

                throw new ApiException(new ApiError(ContentErrorCodes.FileDownloadFailed, 0, e.Message, new JObject { ["url"] = url }), e);
            }
        }

        private void Deliver<T>(Task<T> task, Action<ApiResult<T>> onComplete)
        {
            task.ContinueWith(t =>
            {
                ApiResult<T> result;
                if (t.IsFaulted)
                {
                    var e = t.Exception?.GetBaseException();
                    result = ApiResult<T>.Fail(e is ApiException api ? api.Error : ApiError.Network(e?.Message));
                }
                else if (t.IsCanceled)
                {
                    result = ApiResult<T>.Fail(ApiError.Network("cancelled"));
                }
                else
                {
                    result = ApiResult<T>.Ok(t.Result);
                }

                if (onComplete != null)
                {
                    Dispatcher.Post(() => onComplete(result));
                }
            }, TaskScheduler.Default);
        }

        private JObject Body()
        {
            var body = new JObject();
            if (!string.IsNullOrEmpty(Options.Platform))
            {
                body["platform"] = Options.Platform;
            }

            if (!string.IsNullOrEmpty(Options.AppVersion))
            {
                body["version"] = Options.AppVersion;
            }

            if (!string.IsNullOrEmpty(_rpc.Language))
            {
                body["lang"] = _rpc.Language;
            }

            return body;
        }

        private async Task<T> Call<T>(string id, JObject body, bool readOnly, CancellationToken ct)
        {
            var options = readOnly ? RpcCallOptions.Read : RpcCallOptions.Write;
            var text = await _rpc.CallRpcAsync(id, body.ToString(Formatting.None), options, ct).ConfigureAwait(false);
            try
            {
                return SdkJson.Response<T>(text);
            }
            catch (JsonException e)
            {
                throw new ApiException(ApiError.InvalidResponse(e.Message), e);
            }
        }

        private static void Require(string value, string field)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ApiException(ApiError.Invalid(field, field + " is required"));
            }
        }

        private long Now() => Clock.UtcNow.ToUnixTimeSeconds();

        private static ApiException Offline(string collectionId, Exception inner) =>
            new ApiException(new ApiError(ContentErrorCodes.Offline, 0, "content server unreachable and the collection is force_online", new JObject { ["collectionId"] = collectionId }), inner);

        private static ApiException Corrupt(ContentFile file, string detail) =>
            new ApiException(new ApiError(ContentErrorCodes.FileCorrupt, 0, "downloaded content file does not match: " + detail, new JObject { ["sha256"] = file.Sha256 ?? string.Empty }));

        private void TryDelete(string name)
        {
            try
            {
                Storage.Delete(name);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static DateTimeOffset FromUnix(long seconds) => DateTimeOffset.FromUnixTimeSeconds(seconds);

        private sealed class ContentAnswer
        {
            public string ContentId { get; set; }

            public string Title { get; set; }

            public long Version { get; set; }

            public bool Unchanged { get; set; }

            public MediaContent Content { get; set; }
        }

        private sealed class CollectionAnswer
        {
            public string CollectionId { get; set; }

            public string Version { get; set; }

            public bool Unchanged { get; set; }

            public ContentCollection Collection { get; set; }
        }

        private sealed class ItemAnswer
        {
            public string CollectionId { get; set; }

            public string CollectionVersion { get; set; }

            public string Mode { get; set; }

            public int Index { get; set; } = -1;

            public int Count { get; set; }

            public string ContentId { get; set; }

            public string Title { get; set; }

            public long ContentVersion { get; set; }

            public bool Unchanged { get; set; }

            public MediaContent Content { get; set; }
        }

        private sealed class CollectionsAnswer
        {
            public string Version { get; set; }

            public bool Unchanged { get; set; }

            public List<ContentCollectionInfo> Collections { get; set; }
        }
    }
}
