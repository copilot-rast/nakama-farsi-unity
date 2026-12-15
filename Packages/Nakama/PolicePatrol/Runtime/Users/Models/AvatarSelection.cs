using System;

namespace PolicePatrol.Sdk.Users
{
    public sealed record AvatarSelection(string UserId, string AvatarId, bool Changed, string Status, string StoredAvatarId, DateTimeOffset? UpdatedAt)
    {
        public bool HasAvatar => !string.IsNullOrEmpty(AvatarId);

        public bool IsRetired => Status == AvatarStatus.Retired;
    }

    public sealed record PublicAvatar(string UserId, string AvatarId)
    {
        public bool HasAvatar => !string.IsNullOrEmpty(AvatarId);
    }

    public static class AvatarStatus
    {
        public const string None = "none";
        public const string Active = "active";
        public const string Retired = "retired";
    }

    public static class AvatarErrorCodes
    {
        public const string InvalidId = "AVATAR_INVALID_ID";
        public const string NotFound = "AVATAR_NOT_FOUND";
        public const string NotAvailable = "AVATAR_NOT_AVAILABLE";
        public const string GuestNotAllowed = "AVATAR_GUEST_NOT_ALLOWED";
        public const string ChangesOff = "AVATAR_CHANGES_OFF";
        public const string PublicOff = "AVATAR_PUBLIC_OFF";
        public const string InvalidUser = "AVATAR_INVALID_USER";
        public const string TooManyIds = "AVATAR_TOO_MANY_IDS";
        public const string Unauthenticated = "UNAUTHENTICATED";
        public const string NetworkError = ApiError.NetworkErrorCode;
        public const string InvalidResponse = ApiError.InvalidResponseCode;
    }
}
