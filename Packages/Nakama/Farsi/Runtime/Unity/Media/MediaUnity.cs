#if UNITY_5_3_OR_NEWER
using System;
using System.Collections;
using System.IO;
using NakamaFarsi.Sdk.Media;
using UnityEngine;
using UnityEngine.Networking;

namespace NakamaFarsi.Sdk.Unity.Media
{
    public static class MediaUnity
    {
        public static string FileUrl(string localPath) =>
            string.IsNullOrEmpty(localPath) ? null : new Uri(Path.GetFullPath(localPath)).AbsoluteUri;

        public static Texture2D LoadTexture(string localPath, bool mipmaps = false, bool markNonReadable = true)
        {
            if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath))
            {
                return null;
            }

            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps)
            {
                name = Path.GetFileNameWithoutExtension(localPath),
                wrapMode = TextureWrapMode.Clamp,
            };
            if (!texture.LoadImage(File.ReadAllBytes(localPath), markNonReadable))
            {
                UnityEngine.Object.Destroy(texture);
                return null;
            }

            return texture;
        }

        public static Sprite ToSprite(Texture2D texture, ContentSpriteSettings settings = null)
        {
            if (texture == null)
            {
                return null;
            }

            var s = settings ?? new ContentSpriteSettings();
            var sprite = Sprite.Create(
                texture,
                new Rect(0, 0, texture.width, texture.height),
                new Vector2(s.PivotX, s.PivotY),
                s.PixelsPerUnit > 0 ? s.PixelsPerUnit : 100f);
            sprite.name = texture.name;
            return sprite;
        }

        public static Sprite LoadSprite(string localPath, ContentSpriteSettings settings = null)
        {
            var texture = LoadTexture(localPath);
            return texture == null ? null : ToSprite(texture, settings);
        }

        public static AudioType AudioTypeFor(string mime)
        {
            switch ((mime ?? string.Empty).Split(';')[0].Trim().ToLowerInvariant())
            {
                case "audio/mpeg":
                case "audio/mp3":
                    return AudioType.MPEG;
                case "audio/ogg":
                case "audio/vorbis":
                    return AudioType.OGGVORBIS;
                case "audio/wav":
                case "audio/x-wav":
                case "audio/wave":
                    return AudioType.WAV;
                default:
                    return AudioType.UNKNOWN;
            }
        }

        public static IEnumerator LoadAudioClip(string localPath, string mime, Action<AudioClip, string> onDone)
        {
            if (string.IsNullOrEmpty(localPath) || !File.Exists(localPath))
            {
                onDone?.Invoke(null, "audio file is not on disk");
                yield break;
            }

            using (var request = UnityWebRequestMultimedia.GetAudioClip(FileUrl(localPath), AudioTypeFor(mime)))
            {
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    onDone?.Invoke(null, request.error ?? "audio load failed");
                    yield break;
                }

                var clip = DownloadHandlerAudioClip.GetContent(request);
                if (clip != null)
                {
                    clip.name = Path.GetFileNameWithoutExtension(localPath);
                }

                onDone?.Invoke(clip, clip == null ? "audio load failed" : null);
            }
        }

        public static BannerVideo Video(CollectionItemResult result, BannerBillboard billboard = null) =>
            result == null ? null : Video(result.CollectionId, result.Content, result.File, result.FileUrl, result.LocalPath, billboard);

        public static BannerVideo Video(ContentResult result, BannerBillboard billboard = null) =>
            result == null ? null : Video(string.Empty, result.Content, result.File, result.FileUrl, result.LocalPath, billboard);

        public static BannerVideo Video(string collectionId, MediaContent content, ContentFile file, string httpUrl, string localPath, BannerBillboard billboard = null) =>
            new BannerVideo
            {
                CollectionId = collectionId ?? string.Empty,
                Content = content,
                File = file,
                HttpUrl = httpUrl,
                LocalPath = localPath,
                LocalUrl = FileUrl(localPath),
                Settings = content?.Video ?? new ContentVideoSettings(),
                Billboard = billboard,
            };
    }
}
#endif
