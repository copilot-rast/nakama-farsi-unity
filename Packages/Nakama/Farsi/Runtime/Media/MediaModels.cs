using System.Collections.Generic;
using System.Linq;

namespace NakamaFarsi.Sdk.Media
{
    public static class MediaSizeClass
    {
        public const string Small = "small";
        public const string Medium = "medium";
        public const string Large = "large";
        public const string Default = "default";
    }

    public static class MediaKind
    {
        public const string Image = "image";
        public const string Sprite = "sprite";
        public const string Video = "video";
        public const string Audio = "audio";
    }

    public static class MediaRotation
    {
        public const string Sequential = "sequential";
        public const string Random = "random";
    }

    public static class MediaOfflinePolicy
    {
        public const string OfflineAllowed = "offline_allowed";
        public const string ForceOnline = "force_online";
    }

    public static class MediaActionType
    {
        public const string None = "none";
        public const string Url = "url";
        public const string Screen = "screen";
    }

    public static class MediaErrorCodes
    {
        public const string Offline = "MEDIA_OFFLINE";
        public const string FileCorrupt = "MEDIA_FILE_CORRUPT";
        public const string FileDownloadFailed = "MEDIA_FILE_DOWNLOAD_FAILED";
        public const string ContentNotAvailable = "MEDIA_CONTENT_NOT_AVAILABLE";
        public const string PositionNotFound = "BANNER_LIST_NOT_FOUND";
    }

    public sealed class MediaFile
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

    public sealed class MediaVideoSettings
    {
        public bool Loop { get; set; } = true;

        public bool Autoplay { get; set; } = true;

        public bool Muted { get; set; } = true;

        public float Volume { get; set; } = 1f;

        public bool PlayOnVisible { get; set; } = true;

        public bool RestartOnShow { get; set; }

        public string Aspect { get; set; } = "fit";

        public float PlaybackSpeed { get; set; } = 1f;
    }

    public sealed class MediaSpriteSettings
    {
        public float PixelsPerUnit { get; set; } = 100f;

        public float PivotX { get; set; } = 0.5f;

        public float PivotY { get; set; } = 0.5f;
    }

    public sealed class MediaAction
    {
        public string Type { get; set; } = MediaActionType.None;

        public string Url { get; set; }

        public string Label { get; set; }

        public string Value { get; set; }
    }

    public sealed class MediaContent
    {
        public string Id { get; set; }

        public string Name { get; set; }

        public string Title { get; set; }

        public string MediaClass { get; set; }

        public long Version { get; set; }

        public MediaFile File { get; set; }

        public Dictionary<string, MediaFile> Files { get; set; } = new Dictionary<string, MediaFile>();

        public MediaVideoSettings Video { get; set; }

        public MediaSpriteSettings Sprite { get; set; }

        public MediaAction Action { get; set; }

        public string EndsAt { get; set; }

        public MediaFile FileFor(string sizeClass) => MediaRules.FileFor(this, sizeClass);

        public IEnumerable<MediaFile> AllFiles()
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

    public sealed class MediaPosition
    {
        public string PositionId { get; set; }

        public string Name { get; set; }

        public string Version { get; set; }

        public string SizeClass { get; set; } = MediaSizeClass.Large;

        public string MediaClass { get; set; }

        public string Rotation { get; set; } = MediaRotation.Sequential;

        public string OfflinePolicy { get; set; } = MediaOfflinePolicy.OfflineAllowed;

        public int CacheSeconds { get; set; }

        public List<MediaContent> Contents { get; set; } = new List<MediaContent>();

        public string Selected { get; set; }

        public bool IsForceOnline => OfflinePolicy == MediaOfflinePolicy.ForceOnline;

        public MediaContent Find(string contentName) =>
            string.IsNullOrEmpty(contentName) || Contents == null ? null : Contents.FirstOrDefault(c => c != null && c.Name == contentName);

        public MediaContent SelectedContent => Find(Selected);
    }

    public enum MediaSource
    {
        Server,
        ServerUnchanged,
        Cache,
        OfflineCache,
    }

    public sealed class MediaPositionResult
    {
        public MediaPosition Position { get; set; }

        public string Selected { get; set; }

        public MediaContent Content { get; set; }

        public MediaFile File { get; set; }

        public string LocalPath { get; set; }

        public string FileUrl { get; set; }

        public MediaSource Source { get; set; }

        public ApiError FileError { get; set; }

        public bool HasContent => Content != null;

        public bool IsReady => Content != null && !string.IsNullOrEmpty(LocalPath);

        public string PositionId => Position?.PositionId;
    }

    public sealed class MediaPositionsResult
    {
        public string Version { get; set; }

        public List<MediaPosition> Positions { get; set; } = new List<MediaPosition>();

        public Dictionary<string, string> Selected { get; set; } = new Dictionary<string, string>();

        public MediaSource Source { get; set; }

        public MediaPosition Find(string positionId) => Positions?.FirstOrDefault(p => p != null && p.PositionId == positionId);
    }

    public sealed class MediaContentResult
    {
        public MediaContent Content { get; set; }

        public MediaFile File { get; set; }

        public string LocalPath { get; set; }

        public string FileUrl { get; set; }

        public MediaSource Source { get; set; }

        public ApiError FileError { get; set; }

        public bool IsReady => Content != null && !string.IsNullOrEmpty(LocalPath);
    }

    public sealed class MediaViewItem
    {
        public MediaViewItem()
        {
        }

        public MediaViewItem(string positionId, string content)
        {
            PositionId = positionId ?? string.Empty;
            Content = content;
        }

        public string PositionId { get; set; } = string.Empty;

        public string Content { get; set; }
    }

    public sealed class MediaViewCounted
    {
        public string PositionId { get; set; }

        public string Content { get; set; }

        public bool Unique { get; set; }
    }

    public sealed class MediaViewSkipped
    {
        public string PositionId { get; set; }

        public string Content { get; set; }

        public string Reason { get; set; }
    }

    public sealed class MediaViewReport
    {
        public List<MediaViewCounted> Counted { get; set; } = new List<MediaViewCounted>();

        public List<MediaViewSkipped> Skipped { get; set; } = new List<MediaViewSkipped>();

        public string Day { get; set; }

        public int Queued { get; set; }
    }

    public sealed class MediaClickResult
    {
        public bool Counted { get; set; }

        public string Content { get; set; }

        public MediaAction Action { get; set; }
    }

    public sealed class MediaPruneResult
    {
        public int DeletedFiles { get; set; }

        public long FreedBytes { get; set; }

        public long KeptBytes { get; set; }
    }
}
