#if UNITY_5_3_OR_NEWER
using NakamaFarsi.Sdk.Media;
using UnityEngine;
using UnityEngine.Video;

namespace NakamaFarsi.Sdk.Unity.Media
{
    public sealed class BannerVideo
    {
        public string PositionId { get; set; } = string.Empty;

        public MediaContent Content { get; set; }

        public MediaFile File { get; set; }

        public string HttpUrl { get; set; }

        public string LocalPath { get; set; }

        public string LocalUrl { get; set; }

        public MediaVideoSettings Settings { get; set; } = new MediaVideoSettings();

        public BannerBillboard Billboard { get; set; }

        public string ContentName => Content?.Name;

        public bool IsLocal => !string.IsNullOrEmpty(LocalPath) && System.IO.File.Exists(LocalPath);

        public string Url => IsLocal ? LocalUrl : HttpUrl;

        public int Width => File != null && File.Width > 0 ? File.Width : 0;

        public int Height => File != null && File.Height > 0 ? File.Height : 0;
    }

    public interface IBannerVideoPlayer
    {
        bool Play(BannerVideo video);

        void SetVisible(bool visible);

        void Stop();
    }

    public static class BannerVideoAspect
    {
        public static VideoAspectRatio ToUnity(string aspect)
        {
            switch ((aspect ?? string.Empty).ToLowerInvariant())
            {
                case "fill":
                case "cover":
                    return VideoAspectRatio.FitOutside;
                case "stretch":
                    return VideoAspectRatio.Stretch;
                case "none":
                    return VideoAspectRatio.NoScaling;
                default:
                    return VideoAspectRatio.FitInside;
            }
        }
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(VideoPlayer))]
    [AddComponentMenu("Nakama Farsi/Banner Video (VideoPlayer)")]
    public sealed class VideoPlayerBannerVideo : MonoBehaviour, IBannerVideoPlayer
    {
        [SerializeField] private VideoPlayer player;
        [SerializeField, Min(16)] private int fallbackWidth = 1024;
        [SerializeField, Min(16)] private int fallbackHeight = 512;

        private RenderTexture _texture;
        private BannerVideo _current;
        private bool _visible = true;

        public RenderTexture Texture => _texture;

        public bool Play(BannerVideo video)
        {
            if (video == null || string.IsNullOrEmpty(video.Url))
            {
                return false;
            }

            if (player == null)
            {
                player = GetComponent<VideoPlayer>();
            }

            if (player == null)
            {
                return false;
            }

            var s = video.Settings ?? new MediaVideoSettings();
            var width = video.Width > 0 ? video.Width : fallbackWidth;
            var height = video.Height > 0 ? video.Height : fallbackHeight;
            if (_texture == null || _texture.width != width || _texture.height != height)
            {
                ReleaseTexture();
                _texture = new RenderTexture(width, height, 0) { name = "BannerVideo " + video.ContentName };
                _texture.Create();
            }

            var same = _current != null && _current.Url == video.Url;
            _current = video;
            player.playOnAwake = false;
            player.source = VideoSource.Url;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.targetTexture = _texture;
            player.isLooping = s.Loop;
            player.playbackSpeed = s.PlaybackSpeed > 0 ? s.PlaybackSpeed : 1f;
            player.aspectRatio = BannerVideoAspect.ToUnity(s.Aspect);
            player.audioOutputMode = VideoAudioOutputMode.Direct;
            player.controlledAudioTrackCount = 1;
            player.EnableAudioTrack(0, true);
            player.SetDirectAudioMute(0, s.Muted);
            player.SetDirectAudioVolume(0, Mathf.Clamp01(s.Volume));
            if (!same)
            {
                player.url = video.Url;
            }
            else if (s.RestartOnShow)
            {
                player.time = 0;
            }

            if (video.Billboard != null)
            {
                video.Billboard.ApplyTexture(_texture);
            }

            if (s.Autoplay && (_visible || !s.PlayOnVisible))
            {
                player.Play();
            }
            else
            {
                player.Prepare();
            }

            return true;
        }

        public void SetVisible(bool visible)
        {
            _visible = visible;
            if (player == null || _current == null)
            {
                return;
            }

            var s = _current.Settings ?? new MediaVideoSettings();
            if (!s.PlayOnVisible || !s.Autoplay)
            {
                return;
            }

            if (visible && !player.isPlaying)
            {
                player.Play();
            }
            else if (!visible && player.isPlaying)
            {
                player.Pause();
            }
        }

        public void Stop()
        {
            if (player != null)
            {
                player.Stop();
            }

            _current = null;
        }

        private void OnDestroy()
        {
            Stop();
            ReleaseTexture();
        }

        private void ReleaseTexture()
        {
            if (_texture == null)
            {
                return;
            }

            if (player != null && player.targetTexture == _texture)
            {
                player.targetTexture = null;
            }

            _texture.Release();
            Destroy(_texture);
            _texture = null;
        }
    }
}
#endif
