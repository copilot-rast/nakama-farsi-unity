using System.Collections.Generic;
using System.Linq;

namespace NakamaFarsi.Sdk.Media
{
    public static class ContentSizeClass
    {
        public const string Small = "small";
        public const string Medium = "medium";
        public const string Large = "large";
        public const string Default = "default";
    }

    public static class ContentMediaClass
    {
        public const string Image = "image";
        public const string Sprite = "sprite";
        public const string Video = "video";
        public const string Audio = "audio";
    }

    public static class CollectionRotation
    {
        public const string Sequential = "sequential";
        public const string Random = "random";
    }

    public static class ContentOfflinePolicy
    {
        public const string OfflineAllowed = "offline_allowed";
        public const string ForceOnline = "force_online";
    }

    public static class ContentActionType
    {
        public const string None = "none";
        public const string Url = "url";
        public const string Screen = "screen";
    }

    public static class ContentVideoAspect
    {
        public const string Fit = "fit";
        public const string Fill = "fill";
        public const string Stretch = "stretch";
    }

    public static class ContentErrorCodes
    {
        public const string Offline = "CONTENT_OFFLINE";
        public const string FileCorrupt = "CONTENT_FILE_CORRUPT";
        public const string FileDownloadFailed = "CONTENT_FILE_DOWNLOAD_FAILED";
        public const string ContentNotAvailable = "CONTENT_NOT_AVAILABLE";
        public const string CollectionNotFound = "COLLECTION_NOT_FOUND";
        public const string InvalidMode = "INVALID_MODE";
        public const string InvalidIndex = "INVALID_INDEX";
        public const string InvalidId = "INVALID_ID";
    }

    public sealed class CollectionItemMode
    {
        private CollectionItemMode(string wire, int index)
        {
            Wire = wire;
            Index = index;
        }

        public static readonly CollectionItemMode Default = new CollectionItemMode(string.Empty, 0);
        public static readonly CollectionItemMode Random = new CollectionItemMode("random", 0);
        public static readonly CollectionItemMode First = new CollectionItemMode("first", 0);
        public static readonly CollectionItemMode Sequential = new CollectionItemMode("sequential", 0);

        public static CollectionItemMode At(int index) => new CollectionItemMode("index", index < 0 ? 0 : index);

        public string Wire { get; }

        public int Index { get; }

        public bool IsIndex => Wire == "index";

        public override string ToString() => IsIndex ? "index(" + Index + ")" : string.IsNullOrEmpty(Wire) ? "default" : Wire;
    }

    public sealed class ContentFile
    {
        public string Size { get; set; }

        public string Url { get; set; }

        public string Sha256 { get; set; }

        public long Bytes { get; set; }

        public string Mime { get; set; }

        public int Width { get; set; }

        public int Height { get; set; }

        public long DurationMs { get; set; }

        public bool ExactSize { get; set; } = true;
    }

    public sealed class ContentVideoSettings
    {
        public bool Loop { get; set; } = true;

        public bool Autoplay { get; set; } = true;

        public bool Muted { get; set; } = true;

        public float Volume { get; set; } = 1f;

        public bool PlayOnVisible { get; set; } = true;

        public bool RestartOnShow { get; set; }

        public string Aspect { get; set; } = ContentVideoAspect.Fit;

        public float PlaybackSpeed { get; set; } = 1f;
    }

    public sealed class ContentSpriteSettings
    {
        public float PixelsPerUnit { get; set; } = 100f;

        public float PivotX { get; set; } = 0.5f;

        public float PivotY { get; set; } = 0.5f;
    }

    public sealed class ContentAction
    {
        public string Type { get; set; } = ContentActionType.None;

        public string Url { get; set; }

        public string Label { get; set; }

        public string Value { get; set; }
    }

    public sealed class MediaContent
    {
        public string ContentId { get; set; }

        public string Title { get; set; }

        public string Label { get; set; }

        public string MediaClass { get; set; }

        public long Version { get; set; }

        public ContentFile File { get; set; }

        public Dictionary<string, ContentFile> Files { get; set; } = new Dictionary<string, ContentFile>();

        public ContentVideoSettings Video { get; set; }

        public ContentSpriteSettings Sprite { get; set; }

        public ContentAction Action { get; set; }

        public string EndsAt { get; set; }

        public ContentFile FileFor(string sizeClass) => MediaRules.FileFor(this, sizeClass);

        public IEnumerable<ContentFile> AllFiles()
        {
            if (File != null)
            {
                yield return File;
            }

            if (Files == null)
            {
                yield break;
            }

            foreach (var f in Files.Values)
            {
                if (f != null)
                {
                    yield return f;
                }
            }
        }
    }

    public sealed class ContentCollection
    {
        public string CollectionId { get; set; }

        public string Name { get; set; }

        public string Version { get; set; }

        public string MediaClass { get; set; }

        public string SizeClass { get; set; }

        public string Rotation { get; set; } = CollectionRotation.Sequential;

        public string OfflinePolicy { get; set; } = ContentOfflinePolicy.OfflineAllowed;

        public int CacheSeconds { get; set; }

        public List<MediaContent> Items { get; set; } = new List<MediaContent>();

        public bool IsForceOnline => OfflinePolicy == ContentOfflinePolicy.ForceOnline;

        public MediaContent Find(string contentId) =>
            string.IsNullOrEmpty(contentId) || Items == null ? null : Items.FirstOrDefault(c => c != null && c.ContentId == contentId);

        public MediaContent FindByTitle(string title) =>
            string.IsNullOrEmpty(title) || Items == null ? null : Items.FirstOrDefault(c => c != null && c.Title == title);
    }

    public sealed class ContentCollectionInfo
    {
        public string CollectionId { get; set; }

        public string Name { get; set; }

        public string Version { get; set; }

        public int Count { get; set; }

        public string MediaClass { get; set; }

        public string Rotation { get; set; }

        public string OfflinePolicy { get; set; }

        public int CacheSeconds { get; set; }
    }

    public enum ContentSource
    {
        Server,
        ServerUnchanged,
        Cache,
        OfflineCache,
    }

    public sealed class ContentResult
    {
        public MediaContent Content { get; set; }

        public ContentFile File { get; set; }

        public string LocalPath { get; set; }

        public string FileUrl { get; set; }

        public ContentSource Source { get; set; }

        public ApiError FileError { get; set; }

        public string ContentId => Content?.ContentId;

        public string Title => Content?.Title;

        public bool IsReady => Content != null && !string.IsNullOrEmpty(LocalPath);
    }

    public sealed class CollectionResult
    {
        public ContentCollection Collection { get; set; }

        public ContentSource Source { get; set; }

        public string CollectionId => Collection?.CollectionId;

        public List<MediaContent> Items => Collection?.Items ?? new List<MediaContent>();
    }

    public sealed class CollectionItemResult
    {
        public string CollectionId { get; set; }

        public string CollectionVersion { get; set; }

        public string Mode { get; set; }

        public int Index { get; set; } = -1;

        public int Count { get; set; }

        public MediaContent Content { get; set; }

        public ContentFile File { get; set; }

        public string LocalPath { get; set; }

        public string FileUrl { get; set; }

        public ContentSource Source { get; set; }

        public ApiError FileError { get; set; }

        public string ContentId => Content?.ContentId;

        public string Title => Content?.Title;

        public bool HasContent => Content != null;

        public bool IsReady => Content != null && !string.IsNullOrEmpty(LocalPath);
    }

    public sealed class CollectionsResult
    {
        public string Version { get; set; }

        public List<ContentCollectionInfo> Collections { get; set; } = new List<ContentCollectionInfo>();

        public ContentSource Source { get; set; }

        public ContentCollectionInfo Find(string collectionId) => Collections?.FirstOrDefault(c => c != null && c.CollectionId == collectionId);
    }

    public sealed class ContentViewItem
    {
        public ContentViewItem()
        {
        }

        public ContentViewItem(string collectionId, string contentId, string title = null)
        {
            CollectionId = collectionId ?? string.Empty;
            ContentId = contentId;
            Title = title;
        }

        public static ContentViewItem ByTitle(string collectionId, string title) => new ContentViewItem(collectionId, null, title);

        public string CollectionId { get; set; } = string.Empty;

        public string ContentId { get; set; }

        public string Title { get; set; }

        public bool HasReference => !string.IsNullOrEmpty(ContentId) || !string.IsNullOrEmpty(Title);
    }

    public sealed class ContentViewCounted
    {
        public string CollectionId { get; set; }

        public string ContentId { get; set; }

        public string Title { get; set; }

        public bool Unique { get; set; }
    }

    public sealed class ContentViewSkipped
    {
        public string CollectionId { get; set; }

        public string ContentId { get; set; }

        public string Title { get; set; }

        public string Reason { get; set; }
    }

    public sealed class ContentViewReport
    {
        public List<ContentViewCounted> Counted { get; set; } = new List<ContentViewCounted>();

        public List<ContentViewSkipped> Skipped { get; set; } = new List<ContentViewSkipped>();

        public string Day { get; set; }

        public int Queued { get; set; }
    }

    public sealed class ContentClickResult
    {
        public bool Counted { get; set; }

        public string ContentId { get; set; }

        public string Title { get; set; }

        public ContentAction Action { get; set; }
    }

    public sealed class ContentPruneResult
    {
        public int DeletedFiles { get; set; }

        public long FreedBytes { get; set; }

        public long KeptBytes { get; set; }
    }
}
