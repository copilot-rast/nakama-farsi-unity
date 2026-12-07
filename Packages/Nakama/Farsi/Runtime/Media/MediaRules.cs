using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NakamaFarsi.Sdk.Media
{
    public static class MediaRules
    {
        private static readonly string[] SizeFallback = { ContentSizeClass.Large, ContentSizeClass.Medium, ContentSizeClass.Small };

        private static readonly Dictionary<string, string> MimeExtensions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/png"] = ".png",
            ["image/jpeg"] = ".jpg",
            ["image/jpg"] = ".jpg",
            ["image/webp"] = ".webp",
            ["video/mp4"] = ".mp4",
            ["audio/mpeg"] = ".mp3",
            ["audio/mp3"] = ".mp3",
            ["audio/ogg"] = ".ogg",
            ["audio/wav"] = ".wav",
            ["audio/x-wav"] = ".wav",
            ["audio/wave"] = ".wav",
        };

        public static ContentFile ChooseFile(IDictionary<string, ContentFile> files, string sizeClass)
        {
            if (files == null || files.Count == 0)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(sizeClass) && files.TryGetValue(sizeClass, out var exact) && exact != null)
            {
                return exact;
            }

            if (files.TryGetValue(ContentSizeClass.Default, out var fallback) && fallback != null)
            {
                return fallback;
            }

            foreach (var size in SizeFallback)
            {
                if (files.TryGetValue(size, out var f) && f != null)
                {
                    return f;
                }
            }

            return null;
        }

        public static ContentFile FileFor(MediaContent content, string sizeClass)
        {
            if (content == null)
            {
                return null;
            }

            if (string.IsNullOrEmpty(sizeClass) && content.File != null)
            {
                return content.File;
            }

            return ChooseFile(content.Files, sizeClass) ?? content.File;
        }

        public static bool IsSha256(string sha)
        {
            if (string.IsNullOrEmpty(sha) || sha.Length != 64)
            {
                return false;
            }

            foreach (var c in sha)
            {
                if (!Uri.IsHexDigit(c))
                {
                    return false;
                }
            }

            return true;
        }

        public static string Extension(ContentFile file)
        {
            if (file == null)
            {
                return ".bin";
            }

            if (!string.IsNullOrEmpty(file.Mime) && MimeExtensions.TryGetValue(file.Mime.Split(';')[0].Trim(), out var known))
            {
                return known;
            }

            var path = file.Url ?? string.Empty;
            var cut = path.IndexOfAny(new[] { '?', '#' });
            if (cut >= 0)
            {
                path = path.Substring(0, cut);
            }

            var slash = path.LastIndexOf('/');
            var dot = path.LastIndexOf('.');
            if (dot > slash && dot >= 0)
            {
                var ext = path.Substring(dot).ToLowerInvariant();
                if (ext.Length >= 2 && ext.Length <= 6 && ext.Skip(1).All(char.IsLetterOrDigit))
                {
                    return ext;
                }
            }

            return ".bin";
        }

        public static string FileKey(ContentFile file)
        {
            if (file == null)
            {
                return null;
            }

            if (IsSha256(file.Sha256))
            {
                return file.Sha256.ToLowerInvariant();
            }

            return string.IsNullOrEmpty(file.Url) ? null : "u" + Sha256Hex(Encoding.UTF8.GetBytes(file.Url)).Substring(0, 40);
        }

        public static string FileName(ContentFile file)
        {
            var key = FileKey(file);
            return key == null ? null : key + Extension(file);
        }

        public static string Sha256Hex(byte[] data)
        {
            using (var sha = SHA256.Create())
            {
                return Hex(sha.ComputeHash(data ?? new byte[0]));
            }
        }

        public static string Hex(byte[] hash)
        {
            var sb = new StringBuilder(hash.Length * 2);
            foreach (var b in hash)
            {
                sb.Append(b.ToString("x2", CultureInfo.InvariantCulture));
            }

            return sb.ToString();
        }

        public static string ResolveUrl(string baseUrl, string url)
        {
            if (string.IsNullOrEmpty(url))
            {
                return url;
            }

            if (url.IndexOf("://", StringComparison.Ordinal) > 0)
            {
                return url;
            }

            if (string.IsNullOrEmpty(baseUrl))
            {
                return url;
            }

            if (url.StartsWith("//", StringComparison.Ordinal))
            {
                var colon = baseUrl.IndexOf("://", StringComparison.Ordinal);
                return (colon > 0 ? baseUrl.Substring(0, colon) : "https") + ":" + url;
            }

            var root = baseUrl.TrimEnd('/');
            if (url.StartsWith("/", StringComparison.Ordinal))
            {
                var schemeEnd = root.IndexOf("://", StringComparison.Ordinal);
                var pathStart = schemeEnd > 0 ? root.IndexOf('/', schemeEnd + 3) : -1;
                if (pathStart > 0)
                {
                    root = root.Substring(0, pathStart);
                }

                return root + url;
            }

            return root + "/" + url;
        }

        public static string SafeKey(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return "_";
            }

            var sb = new StringBuilder(id.Length);
            var changed = false;
            foreach (var c in id)
            {
                if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '-')
                {
                    sb.Append(c);
                }
                else
                {
                    sb.Append('_');
                    changed = true;
                }
            }

            if (sb.Length > 80)
            {
                sb.Length = 80;
                changed = true;
            }

            if (changed)
            {
                sb.Append('-').Append(Sha256Hex(Encoding.UTF8.GetBytes(id)).Substring(0, 12));
            }

            return sb.ToString();
        }

        public static bool IsExpired(MediaContent content, DateTimeOffset now)
        {
            if (content == null || string.IsNullOrEmpty(content.EndsAt))
            {
                return false;
            }

            return DateTimeOffset.TryParse(content.EndsAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var ends) && ends <= now;
        }

        public static bool IsFresh(ContentCollection collection, DateTimeOffset savedAt, DateTimeOffset now) =>
            collection != null && collection.CacheSeconds > 0 && now >= savedAt && (now - savedAt).TotalSeconds < collection.CacheSeconds;

        public static bool CanSkipServer(ContentCollection collection, DateTimeOffset savedAt, DateTimeOffset now, bool skipWhileFresh) =>
            skipWhileFresh && collection != null && !collection.IsForceOnline && IsFresh(collection, savedAt, now);

        public static bool CanServeOffline(string offlinePolicy) => offlinePolicy == ContentOfflinePolicy.OfflineAllowed;

        public static int IndexOf(ContentCollection collection, string contentId, DateTimeOffset now)
        {
            if (collection?.Items == null || string.IsNullOrEmpty(contentId))
            {
                return -1;
            }

            return collection.Items.Where(c => c != null && !string.IsNullOrEmpty(c.ContentId) && !IsExpired(c, now)).ToList().FindIndex(c => c.ContentId == contentId);
        }

        public static string LocalPick(ContentCollection collection, CollectionItemMode mode, string last, DateTimeOffset now, Func<MediaContent, bool> usable, Random random)
        {
            if (collection?.Items == null)
            {
                return null;
            }

            mode = mode ?? CollectionItemMode.Default;
            var live = collection.Items.Where(c => c != null && !string.IsNullOrEmpty(c.ContentId) && !IsExpired(c, now)).ToList();
            if (mode.IsIndex)
            {
                if (mode.Index >= live.Count)
                {
                    return null;
                }

                var at = live[mode.Index];
                return usable == null || usable(at) ? at.ContentId : null;
            }

            var ready = live.Where(c => usable == null || usable(c)).ToList();
            if (ready.Count == 0)
            {
                return null;
            }

            if (mode == CollectionItemMode.First)
            {
                return ready[0].ContentId;
            }

            var shuffle = mode == CollectionItemMode.Random || (mode == CollectionItemMode.Default && collection.Rotation == CollectionRotation.Random);
            if (shuffle)
            {
                if (ready.Count == 1)
                {
                    return ready[0].ContentId;
                }

                var pool = ready.Where(c => c.ContentId != last).ToList();
                return pool[(random ?? new Random()).Next(pool.Count)].ContentId;
            }

            var start = live.FindIndex(c => c.ContentId == last);
            for (var i = 1; i <= live.Count; i++)
            {
                var candidate = live[(start + i + live.Count) % live.Count];
                if (ready.Contains(candidate))
                {
                    return candidate.ContentId;
                }
            }

            return ready[0].ContentId;
        }

        public static string PlatformName(string runtimePlatform)
        {
            switch (runtimePlatform)
            {
                case "Android":
                    return "android";
                case "IPhonePlayer":
                    return "ios";
                case "WebGLPlayer":
                    return "web";
                case "WindowsPlayer":
                case "WindowsEditor":
                    return "windows";
                case "OSXPlayer":
                case "OSXEditor":
                    return "macos";
                case "LinuxPlayer":
                case "LinuxEditor":
                    return "linux";
                default:
                    return string.IsNullOrEmpty(runtimePlatform) ? null : runtimePlatform.ToLowerInvariant();
            }
        }
    }
}
