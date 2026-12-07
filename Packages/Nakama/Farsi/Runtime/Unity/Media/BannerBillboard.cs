#if UNITY_5_3_OR_NEWER
using System;
using NakamaFarsi.Sdk.Media;
using UnityEngine;
using UnityEngine.Events;

namespace NakamaFarsi.Sdk.Unity.Media
{
    [Serializable]
    public sealed class BannerTextureEvent : UnityEvent<Texture>
    {
    }

    [Serializable]
    public sealed class BannerSpriteEvent : UnityEvent<Sprite>
    {
    }

    [Serializable]
    public sealed class BannerAudioEvent : UnityEvent<AudioClip>
    {
    }

    [Serializable]
    public sealed class BannerActionEvent : UnityEvent<string, string>
    {
    }

    [DisallowMultipleComponent]
    [AddComponentMenu("Nakama Farsi/Banner Billboard")]
    public sealed class BannerBillboard : MonoBehaviour
    {
        public static Func<MediaClient> DefaultClient { get; set; } = () => NakamaFarsiRunner.Client?.Media;

        [SerializeField] private string positionId;
        [SerializeField] private string contentName;
        [SerializeField] private bool loadOnEnable = true;
        [SerializeField] private bool advanceRotation = true;
        [SerializeField, Min(0f)] private float refreshSeconds;
        [SerializeField] private Renderer targetRenderer;
        [SerializeField, Min(0)] private int materialIndex;
        [SerializeField] private string textureProperty;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private bool playAudio = true;
        [SerializeField] private MonoBehaviour videoPlayer;
        [SerializeField] private bool waitUntilVisible = true;
        [SerializeField] private bool openUrlActions = true;
        [SerializeField] private bool hideWhenEmpty = true;
        [SerializeField] private BannerTextureEvent onTexture = new BannerTextureEvent();
        [SerializeField] private BannerSpriteEvent onSprite = new BannerSpriteEvent();
        [SerializeField] private BannerAudioEvent onAudio = new BannerAudioEvent();
        [SerializeField] private BannerActionEvent onAction = new BannerActionEvent();
        [SerializeField] private UnityEvent onEmpty = new UnityEvent();

        private MaterialPropertyBlock _block;
        private Texture2D _texture;
        private Sprite _sprite;
        private AudioClip _clip;
        private IBannerVideoPlayer _activeVideo;
        private MediaViewItem _pendingView;
        private int _request;
        private float _nextRefresh;
        private bool _lastVisible = true;

        public event Action<BannerBillboard> Shown;

        public event Action<BannerBillboard, ApiError> Failed;

        public event Action<BannerBillboard, MediaClickResult> Clicked;

        public MediaClient Client { get; set; }

        public IBannerVideoPlayer VideoPlayer { get; set; }

        public string PositionId
        {
            get => positionId;
            set => positionId = value;
        }

        public string ContentName
        {
            get => contentName;
            set => contentName = value;
        }

        public MediaPosition Position { get; private set; }

        public MediaContent Content { get; private set; }

        public MediaFile File { get; private set; }

        public string LocalPath { get; private set; }

        public string FileUrl { get; private set; }

        public Texture2D Texture => _texture;

        public Sprite Sprite => _sprite;

        public AudioClip AudioClip => _clip;

        private string ShownPositionId => Position?.PositionId ?? (string.IsNullOrEmpty(positionId) ? string.Empty : positionId);

        private void OnEnable()
        {
            if (loadOnEnable)
            {
                Refresh();
            }
        }

        private void OnDisable()
        {
            _request++;
            _pendingView = null;
            _activeVideo?.Stop();
            _activeVideo = null;
            if (audioSource != null && audioSource.clip == _clip)
            {
                audioSource.Stop();
            }
        }

        private void OnDestroy() => Release();

        private void Update()
        {
            var visible = IsVisible();
            if (_activeVideo != null && visible != _lastVisible)
            {
                _activeVideo.SetVisible(visible);
            }

            _lastVisible = visible;
            if (_pendingView != null && (!waitUntilVisible || visible))
            {
                var item = _pendingView;
                _pendingView = null;
                ResolveClient()?.ReportView(item.PositionId, item.Content);
            }

            if (refreshSeconds > 0f && _nextRefresh > 0f && Time.unscaledTime >= _nextRefresh)
            {
                Refresh();
            }
        }

        public void Refresh()
        {
            var client = ResolveClient();
            _nextRefresh = refreshSeconds > 0f ? Time.unscaledTime + refreshSeconds : 0f;
            if (client == null)
            {
                Fail(new ApiError(ApiError.NotInitializedCode, 0, "BannerBillboard has no MediaClient: initialize NakamaFarsiRunner or set Client"));
                return;
            }

            var id = ++_request;
            if (!string.IsNullOrEmpty(positionId))
            {
                client.GetByPositionId(positionId, r =>
                {
                    if (id != _request || this == null)
                    {
                        return;
                    }

                    if (!r.IsSuccess)
                    {
                        Fail(r.Error);
                        return;
                    }

                    Show(r.Data);
                }, advanceRotation);
                return;
            }

            if (!string.IsNullOrEmpty(contentName))
            {
                client.GetContentByName(contentName, r =>
                {
                    if (id != _request || this == null)
                    {
                        return;
                    }

                    if (!r.IsSuccess)
                    {
                        Fail(r.Error);
                        return;
                    }

                    Show(r.Data);
                });
                return;
            }

            Fail(ApiError.Invalid("positionId", "set positionId or contentName"));
        }

        public void Show(MediaPositionResult result)
        {
            if (result == null)
            {
                ShowEmpty();
                return;
            }

            Position = result.Position;
            Apply(result.Content, result.File, result.LocalPath, result.FileUrl, result.Position?.MediaClass, result.FileError);
        }

        public void Show(MediaContentResult result)
        {
            if (result == null)
            {
                ShowEmpty();
                return;
            }

            Position = null;
            Apply(result.Content, result.File, result.LocalPath, result.FileUrl, null, result.FileError);
        }

        public void Click()
        {
            var content = Content;
            if (content == null)
            {
                return;
            }

            var client = ResolveClient();
            var position = ShownPositionId;
            if (client == null)
            {
                RunAction(content.Action);
                return;
            }

            client.ReportClick(position, content.Name, r =>
            {
                var action = r.IsSuccess && r.Data?.Action != null ? r.Data.Action : content.Action;
                if (r.IsSuccess)
                {
                    Clicked?.Invoke(this, r.Data);
                }

                RunAction(action);
            });
        }

        public void Clear()
        {
            _request++;
            ShowEmpty();
        }

        public void ApplyTexture(Texture texture)
        {
            if (targetRenderer != null)
            {
                _block = _block ?? new MaterialPropertyBlock();
                targetRenderer.GetPropertyBlock(_block, materialIndex);
                if (texture != null)
                {
                    _block.SetTexture(TexturePropertyName(), texture);
                }
                else
                {
                    _block.Clear();
                }

                targetRenderer.SetPropertyBlock(_block, materialIndex);
            }

            if (texture != null)
            {
                onTexture.Invoke(texture);
            }
        }

        public string TexturePropertyName()
        {
            if (!string.IsNullOrEmpty(textureProperty))
            {
                return textureProperty;
            }

            var materials = targetRenderer != null ? targetRenderer.sharedMaterials : null;
            var material = materials != null && materialIndex < materials.Length ? materials[materialIndex] : null;
            return material != null && material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
        }

        private MediaClient ResolveClient() => Client ?? DefaultClient?.Invoke();

        private void Apply(MediaContent content, MediaFile file, string localPath, string fileUrl, string positionClass, ApiError fileError)
        {
            Release();
            Content = content;
            File = file;
            LocalPath = localPath;
            FileUrl = fileUrl;
            if (content == null)
            {
                ShowEmpty();
                return;
            }

            var kind = string.IsNullOrEmpty(content.MediaClass) ? positionClass : content.MediaClass;
            if (kind == MediaKind.Video)
            {
                PlayVideo(content, file, localPath, fileUrl);
                return;
            }

            if (string.IsNullOrEmpty(localPath))
            {
                Fail(fileError ?? new ApiError(MediaErrorCodes.FileDownloadFailed, 0, "media file is not on disk"));
                return;
            }

            if (kind == MediaKind.Audio)
            {
                var id = _request;
                StartCoroutine(MediaUnity.LoadAudioClip(localPath, file?.Mime, (clip, error) =>
                {
                    if (id != _request || this == null)
                    {
                        if (clip != null)
                        {
                            Destroy(clip);
                        }

                        return;
                    }

                    if (clip == null)
                    {
                        Fail(new ApiError(MediaErrorCodes.FileCorrupt, 0, error));
                        return;
                    }

                    _clip = clip;
                    if (audioSource != null)
                    {
                        audioSource.clip = clip;
                        if (playAudio)
                        {
                            audioSource.Play();
                        }
                    }

                    onAudio.Invoke(clip);
                    MarkShown(content);
                }));
                return;
            }

            _texture = MediaUnity.LoadTexture(localPath);
            if (_texture == null)
            {
                Fail(new ApiError(MediaErrorCodes.FileCorrupt, 0, "image could not be decoded (Unity reads png and jpg)"));
                return;
            }

            SetRenderersVisible(true);
            ApplyTexture(_texture);
            if (kind == MediaKind.Sprite || spriteRenderer != null || onSprite.GetPersistentEventCount() > 0)
            {
                _sprite = MediaUnity.ToSprite(_texture, content.Sprite);
                if (spriteRenderer != null)
                {
                    spriteRenderer.sprite = _sprite;
                }

                onSprite.Invoke(_sprite);
            }

            MarkShown(content);
        }

        private void PlayVideo(MediaContent content, MediaFile file, string localPath, string fileUrl)
        {
            var player = VideoPlayer ?? videoPlayer as IBannerVideoPlayer;
            if (player == null)
            {
                Fail(new ApiError(ApiError.InvalidArgumentCode, 0, "video content needs an IBannerVideoPlayer on BannerBillboard.videoPlayer or VideoPlayer"));
                return;
            }

            var video = MediaUnity.Video(ShownPositionId, content, file, fileUrl, localPath, this);
            SetRenderersVisible(true);
            if (!player.Play(video))
            {
                Fail(new ApiError(MediaErrorCodes.FileDownloadFailed, 0, "the video player refused the banner video"));
                return;
            }

            _activeVideo = player;
            _lastVisible = IsVisible();
            player.SetVisible(_lastVisible);
            MarkShown(content);
        }

        private void MarkShown(MediaContent content)
        {
            _pendingView = new MediaViewItem(ShownPositionId, content.Name);
            Shown?.Invoke(this);
        }

        private void ShowEmpty()
        {
            Release();
            Content = null;
            File = null;
            LocalPath = null;
            FileUrl = null;
            if (hideWhenEmpty)
            {
                SetRenderersVisible(false);
            }

            onEmpty.Invoke();
        }

        private void Fail(ApiError error)
        {
            if (hideWhenEmpty && _texture == null && _clip == null && _activeVideo == null)
            {
                SetRenderersVisible(false);
            }

            Failed?.Invoke(this, error);
        }

        private void RunAction(MediaAction action)
        {
            if (action == null || string.IsNullOrEmpty(action.Type) || action.Type == MediaActionType.None)
            {
                return;
            }

            var value = action.Type == MediaActionType.Url ? action.Url : action.Value;
            onAction.Invoke(action.Type, value);
            if (action.Type == MediaActionType.Url && openUrlActions && !string.IsNullOrEmpty(action.Url))
            {
                Application.OpenURL(action.Url);
            }
        }

        private bool IsVisible()
        {
            if (targetRenderer != null)
            {
                return targetRenderer.isVisible;
            }

            if (spriteRenderer != null)
            {
                return spriteRenderer.isVisible;
            }

            return isActiveAndEnabled;
        }

        private void SetRenderersVisible(bool visible)
        {
            if (targetRenderer != null)
            {
                targetRenderer.enabled = visible;
            }

            if (spriteRenderer != null)
            {
                spriteRenderer.enabled = visible;
            }
        }

        private void Release()
        {
            _pendingView = null;
            if (_activeVideo != null)
            {
                _activeVideo.Stop();
                _activeVideo = null;
            }

            if (spriteRenderer != null && _sprite != null && spriteRenderer.sprite == _sprite)
            {
                spriteRenderer.sprite = null;
            }

            if (audioSource != null && _clip != null && audioSource.clip == _clip)
            {
                audioSource.Stop();
                audioSource.clip = null;
            }

            if (_sprite != null)
            {
                Destroy(_sprite);
                _sprite = null;
            }

            if (_texture != null)
            {
                if (targetRenderer != null)
                {
                    ApplyTexture(null);
                }

                Destroy(_texture);
                _texture = null;
            }

            if (_clip != null)
            {
                Destroy(_clip);
                _clip = null;
            }
        }
    }
}
#endif
