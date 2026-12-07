using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace NakamaFarsi.Sdk.Media
{
    public sealed class CachedCollection
    {
        public ContentCollection Collection { get; set; }

        public long SavedAt { get; set; }

        public string LastShown { get; set; }
    }

    public sealed class CachedContentTitle
    {
        public string Title { get; set; }

        public string ContentId { get; set; }
    }

    public sealed class CachedContent
    {
        public MediaContent Content { get; set; }

        public long SavedAt { get; set; }
    }

    public sealed class CachedCollectionPick
    {
        public string CollectionId { get; set; }

        public string ContentId { get; set; }

        public long ContentVersion { get; set; }

        public string CollectionVersion { get; set; }

        public long SavedAt { get; set; }
    }

    public sealed class CachedCollectionIndex
    {
        public string Version { get; set; }

        public long SavedAt { get; set; }

        public List<ContentCollectionInfo> Collections { get; set; } = new List<ContentCollectionInfo>();
    }

    public sealed class MediaCache
    {
        private const string CollectionPrefix = "collection_";
        private const string PickPrefix = "pick_";
        private const string ContentPrefix = "content_";
        private const string TitlePrefix = "title_";
        private const string IndexKey = "index";
        private const string PendingViewsKey = "pending_views";
        private const string PartSuffix = ".part";

        private readonly object _gate = new object();

        public MediaCache(IMediaStorage storage)
        {
            Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public IMediaStorage Storage { get; }

        public static string CollectionKey(string collectionId) => CollectionPrefix + MediaRules.SafeKey(collectionId);

        public static string PickKey(string collectionId) => PickPrefix + MediaRules.SafeKey(collectionId);

        public static string ContentKey(string contentId) => ContentPrefix + MediaRules.SafeKey(contentId);

        public CachedCollection GetCollection(string collectionId) => Read<CachedCollection>(CollectionKey(collectionId));

        public void PutCollection(CachedCollection entry)
        {
            if (entry?.Collection?.CollectionId == null)
            {
                return;
            }

            Write(CollectionKey(entry.Collection.CollectionId), entry);
        }

        public void ForgetCollection(string collectionId)
        {
            lock (_gate)
            {
                Storage.DeleteText(CollectionKey(collectionId));
                Storage.DeleteText(PickKey(collectionId));
            }
        }

        public CachedCollectionPick GetPick(string collectionId) => Read<CachedCollectionPick>(PickKey(collectionId));

        public void PutPick(CachedCollectionPick pick)
        {
            if (pick?.CollectionId == null)
            {
                return;
            }

            Write(PickKey(pick.CollectionId), pick);
        }

        public static string TitleKey(string title) => TitlePrefix + MediaRules.SafeKey(title);

        public CachedContent GetContent(string contentId) => string.IsNullOrEmpty(contentId) ? null : Read<CachedContent>(ContentKey(contentId));

        public string ContentIdForTitle(string title) => string.IsNullOrEmpty(title) ? null : Read<CachedContentTitle>(TitleKey(title))?.ContentId;

        public CachedContent GetContentByTitle(string title)
        {
            var entry = GetContent(ContentIdForTitle(title));
            return entry?.Content != null && entry.Content.Title == title ? entry : null;
        }

        public void PutContent(CachedContent entry)
        {
            if (entry?.Content?.ContentId == null)
            {
                return;
            }

            var old = GetContent(entry.Content.ContentId)?.Content?.Title;
            if (!string.IsNullOrEmpty(old) && old != entry.Content.Title && ContentIdForTitle(old) == entry.Content.ContentId)
            {
                ForgetTitle(old);
            }

            Write(ContentKey(entry.Content.ContentId), entry);
            if (!string.IsNullOrEmpty(entry.Content.Title))
            {
                Write(TitleKey(entry.Content.Title), new CachedContentTitle { Title = entry.Content.Title, ContentId = entry.Content.ContentId });
            }
        }

        public void ForgetContent(string contentId)
        {
            if (string.IsNullOrEmpty(contentId))
            {
                return;
            }

            var title = GetContent(contentId)?.Content?.Title;
            if (!string.IsNullOrEmpty(title) && ContentIdForTitle(title) == contentId)
            {
                ForgetTitle(title);
            }

            lock (_gate)
            {
                Storage.DeleteText(ContentKey(contentId));
            }
        }

        public void ForgetContentByTitle(string title)
        {
            var id = ContentIdForTitle(title);
            if (id != null)
            {
                ForgetContent(id);
            }

            ForgetTitle(title);
        }

        private void ForgetTitle(string title)
        {
            lock (_gate)
            {
                Storage.DeleteText(TitleKey(title));
            }
        }

        public MediaContent FindContent(string contentId, long version, string collectionId = null)
        {
            var own = GetContent(contentId)?.Content;
            if (own != null && own.Version == version)
            {
                return own;
            }

            var inCollection = collectionId == null ? null : GetCollection(collectionId)?.Collection?.Find(contentId);
            return inCollection != null && inCollection.Version == version ? inCollection : null;
        }

        public Dictionary<string, long> KnownContents(string collectionId, int max = 200)
        {
            var known = new Dictionary<string, long>(StringComparer.Ordinal);
            foreach (var c in GetCollection(collectionId)?.Collection?.Items ?? new List<MediaContent>())
            {
                if (c?.ContentId != null && known.Count < max)
                {
                    known[c.ContentId] = c.Version;
                }
            }

            foreach (var c in AllContents())
            {
                if (known.Count >= max)
                {
                    break;
                }

                known[c.Content.ContentId] = c.Content.Version;
            }

            return known;
        }

        public CachedCollectionIndex GetIndex() => Read<CachedCollectionIndex>(IndexKey);

        public void PutIndex(CachedCollectionIndex index) => Write(IndexKey, index);

        public List<ContentViewItem> GetPendingViews() => Read<List<ContentViewItem>>(PendingViewsKey) ?? new List<ContentViewItem>();

        public void PutPendingViews(List<ContentViewItem> items)
        {
            if (items == null || items.Count == 0)
            {
                lock (_gate)
                {
                    Storage.DeleteText(PendingViewsKey);
                }

                return;
            }

            Write(PendingViewsKey, items);
        }

        public bool Has(ContentFile file)
        {
            var name = MediaRules.FileName(file);
            if (name == null || !Storage.Exists(name))
            {
                return false;
            }

            return file.Bytes <= 0 || Storage.Length(name) == file.Bytes;
        }

        public string PathFor(ContentFile file)
        {
            var name = MediaRules.FileName(file);
            return name == null ? null : Storage.FullPath(name);
        }

        public string LocalPathIfCached(ContentFile file) => Has(file) ? PathFor(file) : null;

        public IEnumerable<CachedCollection> AllCollections()
        {
            foreach (var key in Storage.TextKeys().Where(k => k.StartsWith(CollectionPrefix, StringComparison.Ordinal)).ToList())
            {
                var entry = Read<CachedCollection>(key);
                if (entry?.Collection != null)
                {
                    yield return entry;
                }
            }
        }

        public IEnumerable<CachedContent> AllContents()
        {
            foreach (var key in Storage.TextKeys().Where(k => k.StartsWith(ContentPrefix, StringComparison.Ordinal)).ToList())
            {
                var entry = Read<CachedContent>(key);
                if (entry?.Content != null)
                {
                    yield return entry;
                }
            }
        }

        public HashSet<string> ReferencedFiles()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in AllCollections())
            {
                foreach (var c in p.Collection.Items ?? new List<MediaContent>())
                {
                    AddFiles(names, c);
                }
            }

            foreach (var c in AllContents())
            {
                AddFiles(names, c.Content);
            }

            return names;
        }

        public ContentPruneResult Prune(long maxBytes = 0, IEnumerable<string> keep = null)
        {
            var result = new ContentPruneResult();
            var referenced = ReferencedFiles();
            var files = Storage.Files().ToList();
            var survivors = new List<MediaStoredFile>();
            foreach (var f in files)
            {
                if (IsPart(f.Name) && DateTime.UtcNow - f.LastWriteUtc < TimeSpan.FromMinutes(30))
                {
                    continue;
                }

                if (!referenced.Contains(f.Name))
                {
                    DeleteFile(f, result);
                }
                else
                {
                    survivors.Add(f);
                }
            }

            var total = survivors.Sum(f => f.Length);
            if (maxBytes > 0 && total > maxBytes)
            {
                var protectedNames = new HashSet<string>(keep ?? SelectedFiles(), StringComparer.Ordinal);
                foreach (var f in survivors.Where(f => !protectedNames.Contains(f.Name)).OrderBy(f => f.LastWriteUtc).ToList())
                {
                    if (total <= maxBytes)
                    {
                        break;
                    }

                    DeleteFile(f, result);
                    total -= f.Length;
                }
            }

            result.KeptBytes = total;
            return result;
        }

        private IEnumerable<string> SelectedFiles()
        {
            foreach (var p in AllCollections())
            {
                var c = p.Collection.Find(p.LastShown ?? GetPick(p.Collection.CollectionId)?.ContentId);
                var f = MediaRules.FileName(MediaRules.FileFor(c, p.Collection.SizeClass));
                if (f != null)
                {
                    yield return f;
                }
            }

            foreach (var key in Storage.TextKeys().Where(k => k.StartsWith(PickPrefix, StringComparison.Ordinal)).ToList())
            {
                var pick = Read<CachedCollectionPick>(key);
                var f = pick?.ContentId == null ? null : MediaRules.FileName(GetContent(pick.ContentId)?.Content?.File);
                if (f != null)
                {
                    yield return f;
                }
            }
        }

        private void DeleteFile(MediaStoredFile f, ContentPruneResult result)
        {
            try
            {
                Storage.Delete(f.Name);
                result.DeletedFiles++;
                result.FreedBytes += f.Length;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static void AddFiles(HashSet<string> names, MediaContent content)
        {
            if (content == null)
            {
                return;
            }

            foreach (var f in content.AllFiles())
            {
                var n = MediaRules.FileName(f);
                if (n != null)
                {
                    names.Add(n);
                }
            }
        }

        internal static bool IsPart(string name) => name != null && name.EndsWith(PartSuffix, StringComparison.Ordinal);

        internal static string PartName(string name) => name + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + PartSuffix;

        private T Read<T>(string key)
            where T : class
        {
            string text;
            lock (_gate)
            {
                text = Storage.ReadText(key);
            }

            if (string.IsNullOrEmpty(text))
            {
                return null;
            }

            try
            {
                return JsonConvert.DeserializeObject<T>(text, SdkJson.Settings);
            }
            catch (JsonException)
            {
                return null;
            }
        }

        private void Write(string key, object value)
        {
            var text = JsonConvert.SerializeObject(value, SdkJson.Settings);
            lock (_gate)
            {
                Storage.WriteText(key, text);
            }
        }
    }
}
