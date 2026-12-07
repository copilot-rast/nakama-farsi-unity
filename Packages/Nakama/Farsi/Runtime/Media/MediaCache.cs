using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;

namespace NakamaFarsi.Sdk.Media
{
    public sealed class CachedMediaPosition
    {
        public MediaPosition Position { get; set; }

        public long SavedAt { get; set; }

        public string LastShown { get; set; }
    }

    public sealed class CachedMediaContent
    {
        public MediaContent Content { get; set; }

        public long SavedAt { get; set; }
    }

    public sealed class CachedMediaIndex
    {
        public string Version { get; set; }

        public long SavedAt { get; set; }

        public List<string> PositionIds { get; set; } = new List<string>();
    }

    public sealed class MediaCache
    {
        private const string PositionPrefix = "position_";
        private const string ContentPrefix = "content_";
        private const string IndexKey = "index";
        private const string PendingViewsKey = "pending_views";
        private const string PartSuffix = ".part";

        private readonly object _gate = new object();

        public MediaCache(IMediaStorage storage)
        {
            Storage = storage ?? throw new ArgumentNullException(nameof(storage));
        }

        public IMediaStorage Storage { get; }

        public static string PositionKey(string positionId) => PositionPrefix + MediaRules.SafeKey(positionId);

        public static string ContentKey(string name) => ContentPrefix + MediaRules.SafeKey(name);

        public CachedMediaPosition GetPosition(string positionId) => Read<CachedMediaPosition>(PositionKey(positionId));

        public void PutPosition(CachedMediaPosition entry)
        {
            if (entry?.Position?.PositionId == null)
            {
                return;
            }

            Write(PositionKey(entry.Position.PositionId), entry);
        }

        public void ForgetPosition(string positionId)
        {
            lock (_gate)
            {
                Storage.DeleteText(PositionKey(positionId));
            }
        }

        public CachedMediaContent GetContent(string name) => Read<CachedMediaContent>(ContentKey(name));

        public void PutContent(CachedMediaContent entry)
        {
            if (entry?.Content?.Name == null)
            {
                return;
            }

            Write(ContentKey(entry.Content.Name), entry);
        }

        public void ForgetContent(string name)
        {
            lock (_gate)
            {
                Storage.DeleteText(ContentKey(name));
            }
        }

        public CachedMediaIndex GetIndex() => Read<CachedMediaIndex>(IndexKey);

        public void PutIndex(CachedMediaIndex index) => Write(IndexKey, index);

        public List<MediaViewItem> GetPendingViews() => Read<List<MediaViewItem>>(PendingViewsKey) ?? new List<MediaViewItem>();

        public void PutPendingViews(List<MediaViewItem> items)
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

        public bool Has(MediaFile file)
        {
            var name = MediaRules.FileName(file);
            if (name == null || !Storage.Exists(name))
            {
                return false;
            }

            return file.Bytes <= 0 || Storage.Length(name) == file.Bytes;
        }

        public string PathFor(MediaFile file)
        {
            var name = MediaRules.FileName(file);
            return name == null ? null : Storage.FullPath(name);
        }

        public string LocalPathIfCached(MediaFile file) => Has(file) ? PathFor(file) : null;

        public IEnumerable<CachedMediaPosition> AllPositions()
        {
            foreach (var key in Storage.TextKeys().Where(k => k.StartsWith(PositionPrefix, StringComparison.Ordinal)).ToList())
            {
                var entry = Read<CachedMediaPosition>(key);
                if (entry?.Position != null)
                {
                    yield return entry;
                }
            }
        }

        public IEnumerable<CachedMediaContent> AllContents()
        {
            foreach (var key in Storage.TextKeys().Where(k => k.StartsWith(ContentPrefix, StringComparison.Ordinal)).ToList())
            {
                var entry = Read<CachedMediaContent>(key);
                if (entry?.Content != null)
                {
                    yield return entry;
                }
            }
        }

        public HashSet<string> ReferencedFiles()
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in AllPositions())
            {
                foreach (var c in p.Position.Contents ?? new List<MediaContent>())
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

        public MediaPruneResult Prune(long maxBytes = 0, IEnumerable<string> keep = null)
        {
            var result = new MediaPruneResult();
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
            foreach (var p in AllPositions())
            {
                var c = p.Position.Find(p.LastShown ?? p.Position.Selected);
                var f = MediaRules.FileName(MediaRules.FileFor(c, p.Position.SizeClass));
                if (f != null)
                {
                    yield return f;
                }
            }
        }

        private void DeleteFile(MediaStoredFile f, MediaPruneResult result)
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
