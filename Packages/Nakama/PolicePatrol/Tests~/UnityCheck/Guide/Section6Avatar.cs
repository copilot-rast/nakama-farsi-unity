namespace GuideCheck.Section6Avatar
{
    using System;
    using PolicePatrol.Sdk;
    using PolicePatrol.Sdk.Users;
    using UnityEngine;

    public sealed class GameDataService
    {
        public string UserId;
        public event Action<string, string> AvatarSelected;

        public bool ApplyProfileAvatar(string userId, string assetId) => userId == UserId;

        public void SelectAvatar(string assetId) => AvatarSelected?.Invoke(UserId, assetId);
    }

    public sealed class AvatarProfileSync : IDisposable
    {
        private readonly GameDataService _game;
        private int _ticket;

        public AvatarProfileSync(GameDataService game)
        {
            _game = game;
            _game.AvatarSelected += OnSelected;
        }

        public void Dispose() => _game.AvatarSelected -= OnSelected;

        private void OnSelected(string userId, string assetId)
        {
            var ticket = ++_ticket;
            ProfileProvider.SetAvatar(assetId, r =>
            {
                if (ticket != _ticket || userId != _game.UserId)
                {
                    return;
                }

                if (r.IsSuccess)
                {
                    if (r.Data.UserId == _game.UserId)
                    {
                        _game.ApplyProfileAvatar(r.Data.UserId, r.Data.AvatarId);
                    }

                    return;
                }

                if (ProfileProvider.IsUnavailableAvatar(r.Error) || r.Error.Code == AvatarErrorCodes.GuestNotAllowed || r.Error.Code == AvatarErrorCodes.ChangesOff)
                {
                    ProfileProvider.GetAvatar(back =>
                    {
                        if (back.IsSuccess && ticket == _ticket && back.Data.UserId == _game.UserId)
                        {
                            _game.ApplyProfileAvatar(back.Data.UserId, back.Data.AvatarId);
                        }
                    });
                    return;
                }

                Debug.LogWarning("avatar not saved yet, keep the local choice and send it again later: " + r.Error.Code);
            });
        }
    }

    public static class AvatarOfOthers
    {
        public static void Load(string[] userIds, Action<string, string> show)
        {
            ProfileProvider.GetAvatars(userIds, r =>
            {
                if (!r.IsSuccess)
                {
                    return;
                }

                foreach (var a in r.Data)
                {
                    show(a.UserId, a.AvatarId);
                }
            });
        }
    }
}
