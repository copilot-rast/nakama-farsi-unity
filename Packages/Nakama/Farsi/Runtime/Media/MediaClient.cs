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

        public bool DownloadSelected { get; set; } = true;

        public bool VerifySha256 { get; set; } = true;

        public int DownloadTimeoutSeconds { get; set; } = 120;

        public long MaxCacheBytes { get; set; }

        public bool ContentOfflineFallback { get; set; } = true;

        public int MaxPendingViews { get; set; } = 200;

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
        public const string PositionRpc = "publication_media_position";
        public const string PositionsRpc = "publication_media_positions";
        public const string ContentRpc = "publication_media_content";
        public const string ViewRpc = "publication_media_view";
        public const string ClickRpc = "publication_media_click";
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

        public string ResolveUrl(MediaFile file) => file == null ? null : ResolveUrl(file.Url);

        public Task<MediaPositionResult> GetByPositionIdAsync(string positionId, bool advance = true, CancellationToken ct = default) =>
            GetByPositionIdCore(positionId, advance, false, ct);

        private async Task<MediaPositionResult> GetByPositionIdCore(string positionId, bool advance, bool full, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(positionId))
            {
                throw new ApiException(ApiError.Invalid("positionId", "positionId is required"));
            }

            var cached = Cache.GetPosition(positionId);
            var now = Clock.UtcNow;
            if (!full && cached != null && MediaRules.CanSkipServer(cached.Position, FromUnix(cached.SavedAt), now, Options.SkipServerWhileFresh))
            {
                return await LocalPick(cached, advance, MediaSource.Cache, ct).ConfigureAwait(false);
            }

            var body = Body();
            body["positionId"] = positionId;
            body["knownVersion"] = full ? string.Empty : cached?.Position?.Version ?? string.Empty;
            body["advance"] = advance;
            PositionAnswer answer;
            try
            {
                answer = await Call<PositionAnswer>(PositionRpc, body, !advance, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                if (cached?.Position == null)
                {
                    throw;
                }

                if (!MediaRules.CanServeOffline(cached.Position))
                {
                    throw Offline("positionId", positionId, e);
                }

                return await LocalPick(cached, advance, MediaSource.OfflineCache, ct).ConfigureAwait(false);
            }
            catch (ApiException e) when (e.Error.Code == MediaErrorCodes.PositionNotFound)
            {
                Cache.ForgetPosition(positionId);
                throw;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty media position answer"));
            }

            MediaPosition position;
            MediaSource source;
            if (answer.Unchanged)
            {
                if (cached?.Position == null)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged answer without a cached position"));
                    }

                    return await GetByPositionIdCore(positionId, advance, true, ct).ConfigureAwait(false);
                }

                position = cached.Position;
                position.Version = answer.Version ?? position.Version;
                if (!string.IsNullOrEmpty(answer.OfflinePolicy))
                {
                    position.OfflinePolicy = answer.OfflinePolicy;
                }

                if (answer.CacheSeconds.HasValue)
                {
                    position.CacheSeconds = answer.CacheSeconds.Value;
                }

                position.Selected = answer.Selected;
                source = MediaSource.ServerUnchanged;
            }
            else
            {
                position = answer.Position ?? throw new ApiException(ApiError.InvalidResponse("media position answer without position"));
                position.PositionId = position.PositionId ?? answer.PositionId ?? positionId;
                position.Version = position.Version ?? answer.Version;
                position.Selected = answer.Selected ?? position.Selected;
                source = MediaSource.Server;
            }

            Cache.PutPosition(new CachedMediaPosition
            {
                Position = position,
                SavedAt = now.ToUnixTimeSeconds(),
                LastShown = position.Selected ?? cached?.LastShown,
            });
            return await Finish(position, position.Selected, source, ct).ConfigureAwait(false);
        }

        private async Task<MediaPositionResult> LocalPick(CachedMediaPosition cached, bool advance, MediaSource source, CancellationToken ct)
        {
            var position = cached.Position;
            Func<MediaContent, bool> usable = null;
            if (source == MediaSource.OfflineCache)
            {
                usable = c => Cache.Has(MediaRules.FileFor(c, position.SizeClass));
            }

            string pick;
            lock (_randomGate)
            {
                pick = MediaRules.NextLocalPick(position, cached.LastShown ?? position.Selected, Clock.UtcNow, usable, Random, advance);
            }

            position.Selected = pick;
            if (pick != null)
            {
                cached.LastShown = pick;
            }

            Cache.PutPosition(cached);
            return await Finish(position, pick, source, ct).ConfigureAwait(false);
        }

        private async Task<MediaPositionResult> Finish(MediaPosition position, string selected, MediaSource source, CancellationToken ct)
        {
            var content = position.Find(selected);
            var file = MediaRules.FileFor(content, position.SizeClass);
            var result = new MediaPositionResult
            {
                Position = position,
                Selected = content?.Name,
                Content = content,
                File = file,
                FileUrl = ResolveUrl(file),
                Source = source,
            };
            result.LocalPath = await LocalFile(file, source, e => result.FileError = e, ct).ConfigureAwait(false);
            return result;
        }

        private async Task<string> LocalFile(MediaFile file, MediaSource source, Action<ApiError> failed, CancellationToken ct)
        {
            if (file == null)
            {
                return null;
            }

            var local = Cache.LocalPathIfCached(file);
            if (local != null || source == MediaSource.OfflineCache || !Options.DownloadSelected)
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

        public Task<MediaPositionsResult> GetAllPositionsAsync(bool advance = true, bool downloadSelected = false, CancellationToken ct = default) =>
            GetAllPositionsCore(advance, downloadSelected, false, ct);

        private async Task<MediaPositionsResult> GetAllPositionsCore(bool advance, bool downloadSelected, bool full, CancellationToken ct)
        {
            var index = Cache.GetIndex();
            var cached = (index?.PositionIds ?? new List<string>()).Select(id => Cache.GetPosition(id)).ToList();
            var haveAll = index != null && cached.All(c => c?.Position != null);
            var body = Body();
            body["knownVersion"] = !full && haveAll ? index.Version ?? string.Empty : string.Empty;
            body["advance"] = advance;
            var now = Clock.UtcNow;
            PositionsAnswer answer;
            try
            {
                answer = await Call<PositionsAnswer>(PositionsRpc, body, !advance, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (IsUnreachable(e, ct))
            {
                var known = cached.Where(c => c?.Position != null).ToList();
                if (known.Count == 0)
                {
                    throw;
                }

                var offline = new MediaPositionsResult { Version = index?.Version, Source = MediaSource.OfflineCache };
                foreach (var entry in known.Where(c => MediaRules.CanServeOffline(c.Position)))
                {
                    var r = await LocalPick(entry, advance, MediaSource.OfflineCache, ct).ConfigureAwait(false);
                    offline.Positions.Add(r.Position);
                    offline.Selected[r.Position.PositionId] = r.Selected;
                }

                return offline;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty media positions answer"));
            }

            var selected = answer.Selected ?? new Dictionary<string, string>();
            var result = new MediaPositionsResult { Version = answer.Version, Selected = selected };
            if (answer.Unchanged)
            {
                if (!haveAll)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged answer without cached positions"));
                    }

                    return await GetAllPositionsCore(advance, downloadSelected, true, ct).ConfigureAwait(false);
                }

                result.Source = MediaSource.ServerUnchanged;
                foreach (var entry in cached)
                {
                    entry.Position.Selected = selected.TryGetValue(entry.Position.PositionId, out var s) ? s : entry.Position.Selected;
                    entry.SavedAt = now.ToUnixTimeSeconds();
                    entry.LastShown = entry.Position.Selected ?? entry.LastShown;
                    Cache.PutPosition(entry);
                    result.Positions.Add(entry.Position);
                }
            }
            else
            {
                result.Source = MediaSource.Server;
                var fresh = answer.Positions ?? new List<MediaPosition>();
                var keepIds = new HashSet<string>(fresh.Where(p => p?.PositionId != null).Select(p => p.PositionId), StringComparer.Ordinal);
                foreach (var old in cached.Where(c => c?.Position?.PositionId != null && !keepIds.Contains(c.Position.PositionId)))
                {
                    Cache.ForgetPosition(old.Position.PositionId);
                }

                foreach (var p in fresh.Where(p => p?.PositionId != null))
                {
                    if (selected.TryGetValue(p.PositionId, out var s))
                    {
                        p.Selected = s;
                    }
                    else
                    {
                        selected[p.PositionId] = p.Selected;
                    }

                    var previous = Cache.GetPosition(p.PositionId);
                    Cache.PutPosition(new CachedMediaPosition { Position = p, SavedAt = now.ToUnixTimeSeconds(), LastShown = p.Selected ?? previous?.LastShown });
                    result.Positions.Add(p);
                }

                Cache.PutIndex(new CachedMediaIndex { Version = answer.Version, SavedAt = now.ToUnixTimeSeconds(), PositionIds = keepIds.ToList() });
            }

            if (downloadSelected)
            {
                foreach (var p in result.Positions)
                {
                    var file = MediaRules.FileFor(p.SelectedContent, p.SizeClass);
                    await LocalFile(file, MediaSource.Server, null, ct).ConfigureAwait(false);
                }
            }

            return result;
        }

        public Task<MediaContentResult> GetContentByNameAsync(string name, string sizeClass = null, CancellationToken ct = default) =>
            GetContentByNameCore(name, sizeClass, false, ct);

        private async Task<MediaContentResult> GetContentByNameCore(string name, string sizeClass, bool full, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(name))
            {
                throw new ApiException(ApiError.Invalid("name", "name is required"));
            }

            var cached = Cache.GetContent(name);
            var body = Body();
            body["name"] = name;
            if (!full && cached?.Content != null)
            {
                body["knownVersion"] = cached.Content.Version;
            }

            ContentAnswer answer;
            MediaContent content;
            MediaSource source;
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

                return await ContentResult(cached.Content, sizeClass, MediaSource.OfflineCache, ct).ConfigureAwait(false);
            }
            catch (ApiException e) when (e.Error.Code == MediaErrorCodes.ContentNotAvailable)
            {
                Cache.ForgetContent(name);
                throw;
            }

            if (answer == null)
            {
                throw new ApiException(ApiError.InvalidResponse("empty media content answer"));
            }

            if (answer.Unchanged)
            {
                if (cached?.Content == null)
                {
                    if (full)
                    {
                        throw new ApiException(ApiError.InvalidResponse("unchanged answer without a cached content"));
                    }

                    return await GetContentByNameCore(name, sizeClass, true, ct).ConfigureAwait(false);
                }

                content = cached.Content;
                source = MediaSource.ServerUnchanged;
            }
            else
            {
                content = answer.Content ?? throw new ApiException(ApiError.InvalidResponse("media content answer without content"));
                content.Name = content.Name ?? name;
                source = MediaSource.Server;
            }

            Cache.PutContent(new CachedMediaContent { Content = content, SavedAt = Clock.UtcNow.ToUnixTimeSeconds() });
            return await ContentResult(content, sizeClass, source, ct).ConfigureAwait(false);
        }

        private async Task<MediaContentResult> ContentResult(MediaContent content, string sizeClass, MediaSource source, CancellationToken ct)
        {
            var file = MediaRules.FileFor(content, sizeClass);
            var result = new MediaContentResult { Content = content, File = file, FileUrl = ResolveUrl(file), Source = source };
            result.LocalPath = await LocalFile(file, source, e => result.FileError = e, ct).ConfigureAwait(false);
            return result;
        }

        public Task<MediaViewReport> ReportViewAsync(string positionId, string contentName, CancellationToken ct = default) =>
            ReportViewsAsync(new[] { new MediaViewItem(positionId, contentName) }, ct);

        public Task<MediaViewReport> FlushPendingViewsAsync(CancellationToken ct = default) =>
            ReportViewsAsync(Enumerable.Empty<MediaViewItem>(), ct);

        public async Task<MediaViewReport> ReportViewsAsync(IEnumerable<MediaViewItem> items, CancellationToken ct = default)
        {
            var fresh = (items ?? Enumerable.Empty<MediaViewItem>()).Where(i => i != null && !string.IsNullOrEmpty(i.Content)).ToList();
            await _views.WaitAsync(ct).ConfigureAwait(false);
            try
            {
                var queue = Cache.GetPendingViews();
                queue.AddRange(fresh);
                var report = new MediaViewReport();
                var sent = 0;
                while (sent < queue.Count)
                {
                    var chunk = queue.Skip(sent).Take(MaxViewsPerCall).ToList();
                    var body = Body();
                    body["items"] = new JArray(chunk.Select(i => new JObject { ["positionId"] = i.PositionId ?? string.Empty, ["content"] = i.Content }));
                    try
                    {
                        var answer = await Call<MediaViewReport>(ViewRpc, body, false, ct).ConfigureAwait(false);
                        if (answer != null)
                        {
                            report.Counted.AddRange(answer.Counted ?? new List<MediaViewCounted>());
                            report.Skipped.AddRange(answer.Skipped ?? new List<MediaViewSkipped>());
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

        public async Task<MediaClickResult> ReportClickAsync(string positionId, string contentName, CancellationToken ct = default)
        {
            if (string.IsNullOrEmpty(contentName))
            {
                throw new ApiException(ApiError.Invalid("content", "content is required"));
            }

            var body = Body();
            body["positionId"] = positionId ?? string.Empty;
            body["content"] = contentName;
            return await Call<MediaClickResult>(ClickRpc, body, false, ct).ConfigureAwait(false) ?? new MediaClickResult { Content = contentName };
        }

        public bool HasFile(MediaFile file) => Cache.Has(file);

        public string LocalPath(MediaFile file) => Cache.LocalPathIfCached(file);

        public Task<string> EnsureFileAsync(MediaFile file, CancellationToken ct = default)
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

        private async Task<string> Download(MediaFile file, string name, CancellationToken ct)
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

                throw new ApiException(new ApiError(MediaErrorCodes.FileDownloadFailed, 0, e.Message, new JObject { ["url"] = url }), e);
            }
        }

        public MediaPruneResult PruneCache(long maxBytes = -1) => Cache.Prune(maxBytes < 0 ? Options.MaxCacheBytes : maxBytes);

        public void GetByPositionId(string positionId, Action<ApiResult<MediaPositionResult>> onComplete, bool advance = true) =>
            Deliver(GetByPositionIdAsync(positionId, advance), onComplete);

        public void GetAllPositions(Action<ApiResult<MediaPositionsResult>> onComplete, bool advance = true, bool downloadSelected = false) =>
            Deliver(GetAllPositionsAsync(advance, downloadSelected), onComplete);

        public void GetContentByName(string name, Action<ApiResult<MediaContentResult>> onComplete, string sizeClass = null) =>
            Deliver(GetContentByNameAsync(name, sizeClass), onComplete);

        public void ReportView(string positionId, string contentName, Action<ApiResult<MediaViewReport>> onComplete = null) =>
            Deliver(ReportViewAsync(positionId, contentName), onComplete);

        public void ReportViews(IEnumerable<MediaViewItem> items, Action<ApiResult<MediaViewReport>> onComplete = null) =>
            Deliver(ReportViewsAsync(items), onComplete);

        public void ReportClick(string positionId, string contentName, Action<ApiResult<MediaClickResult>> onComplete = null) =>
            Deliver(ReportClickAsync(positionId, contentName), onComplete);

        public void EnsureFile(MediaFile file, Action<ApiResult<string>> onComplete) =>
            Deliver(EnsureFileAsync(file), onComplete);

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

        private static ApiException Offline(string field, string id, Exception inner) =>
            new ApiException(new ApiError(MediaErrorCodes.Offline, 0, "media server unreachable and the position is force_online", new JObject { [field] = id }), inner);

        private static ApiException Corrupt(MediaFile file, string detail) =>
            new ApiException(new ApiError(MediaErrorCodes.FileCorrupt, 0, "downloaded media file does not match: " + detail, new JObject { ["sha256"] = file.Sha256 ?? string.Empty }));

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

        private sealed class PositionAnswer
        {
            public string PositionId { get; set; }

            public string Version { get; set; }

            public bool Unchanged { get; set; }

            public MediaPosition Position { get; set; }

            public string Selected { get; set; }

            public string OfflinePolicy { get; set; }

            public int? CacheSeconds { get; set; }
        }

        private sealed class PositionsAnswer
        {
            public string Version { get; set; }

            public bool Unchanged { get; set; }

            public List<MediaPosition> Positions { get; set; }

            public Dictionary<string, string> Selected { get; set; }
        }

        private sealed class ContentAnswer
        {
            public string Name { get; set; }

            public long Version { get; set; }

            public bool Unchanged { get; set; }

            public MediaContent Content { get; set; }
        }
    }
}
