using System;
using System.Linq;
using System.Threading.Tasks;
using Nakama;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Auth;
using NF = NakamaFarsi.Sdk;

namespace PolicePatrol.Sdk.Users
{
    public static class ProfileProvider
    {
        public static void GetMe(Action<ApiResult<CurrentUser>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, AuthProvider.Me, null, "account_me");

        public static void Update(string name, string lastName, DateTime? born, JToken metadata, Action<ApiResult<CurrentUser>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var display = string.Join(" ", new[] { name, lastName }).Trim();
                await Account(c, s => c.Core.Client.UpdateAccountAsync(s, null, display)).ConfigureAwait(false);
                return await AuthProvider.Me(c).ConfigureAwait(false);
            }, null, "update profile");

        public static void SetDeviceId(string deviceId, Action<ApiResult<CurrentUser>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                await Account(c, s => c.Core.Client.LinkDeviceAsync(s, deviceId)).ConfigureAwait(false);
                return await AuthProvider.Me(c).ConfigureAwait(false);
            }, null, "link device");

        public static void SetFirebaseId(string firebaseId, Action<ApiResult<CurrentUser>> onComplete) =>
            onComplete?.Invoke(ApiResult<CurrentUser>.Fail(ApiError.NotSupported("Firebase id")));

        public static void SetLanguage(string languageId, Action<ApiResult<CurrentUser>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                await c.Rpc("base_set_language", new JObject { ["lang"] = languageId }, false).ConfigureAwait(false);
                return await AuthProvider.Me(c).ConfigureAwait(false);
            }, null, "set language");

        public static void AccountRules(Action<ApiResult<AccountRules>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var r = await c.Rpc("account_rules", new JObject(), true).ConfigureAwait(false);
                return new AccountRules(J.Int(r, "usernameMin", 3), J.Int(r, "usernameMax", 20), J.Int(r, "passwordMin", 7), J.Int(r, "passwordMax", 72));
            }, null, "account_rules");

        public static void SetUsername(string username, Action<ApiResult<CurrentUser>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                await Account(c, s => c.Core.Client.UpdateAccountAsync(s, username?.Trim())).ConfigureAwait(false);
                var me = await AuthProvider.Me(c).ConfigureAwait(false);
                return me with { Username = me.Username ?? username?.Trim(), HasUsername = true };
            }, null, "set username");

        public static void GetPublic(string userId, Action<ApiResult<PublicProfile>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var r = await c.Rpc("social_profile", new JObject { ["userId"] = userId }, true).ConfigureAwait(false);
                if (!(r is JObject p) || string.IsNullOrEmpty(J.Str(p, "userId")))
                {
                    throw new SdkFailure(new ApiError(0, ApiError.InvalidResponseCode, r, "social_profile sent no profile"));
                }

                return new PublicProfile(J.Str(p, "userId"), J.Str(p, "username"), J.Str(p, "displayName"), null, J.Str(p, "avatarAssetId"), null, false, J.TimeOr(p, "createdAt"));
            }, null, "social_profile");

        public static void GetAvatar(Action<ApiResult<AvatarSelection>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var user = c.Core.Session.UserId;
                var r = await c.Rpc("pp_avatar_get", new JObject(), true).ConfigureAwait(false);
                return Avatar(user, r, "pp_avatar_get");
            }, null, "pp_avatar_get");

        public static void SetAvatar(string avatarId, Action<ApiResult<AvatarSelection>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var user = c.Core.Session.UserId;
                var id = string.IsNullOrWhiteSpace(avatarId) ? null : avatarId.Trim();
                var r = await c.Rpc("pp_avatar_set", new JObject { ["avatarAssetId"] = id }, false).ConfigureAwait(false);
                return Avatar(user, r, "pp_avatar_set");
            }, null, "pp_avatar_set");

        public static void ClearAvatar(Action<ApiResult<AvatarSelection>> onComplete) => SetAvatar(null, onComplete);

        public static void GetAvatars(string[] userIds, Action<ApiResult<PublicAvatar[]>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var r = await c.Rpc("pp_avatar_get", new JObject { ["userIds"] = new JArray(userIds ?? Array.Empty<string>()) }, true).ConfigureAwait(false);
                if (!(r?["items"] is JArray items))
                {
                    throw new SdkFailure(new ApiError(0, ApiError.InvalidResponseCode, r, "pp_avatar_get sent no items"));
                }

                return items.Select(i => new PublicAvatar(J.Str(i, "userId"), J.Str(i, "avatarAssetId"))).ToArray();
            }, null, "pp_avatar_get");

        public static bool IsSessionExpired(ApiError error) => error?.Code == AvatarErrorCodes.Unauthenticated || error?.Status == 401;

        public static bool IsUnavailableAvatar(ApiError error) =>
            error?.Code == AvatarErrorCodes.NotFound || error?.Code == AvatarErrorCodes.NotAvailable || error?.Code == AvatarErrorCodes.InvalidId;

        internal static AvatarSelection Avatar(string userId, JToken r, string rpc)
        {
            if (!(r is JObject o) || !o.ContainsKey("avatarAssetId"))
            {
                throw new SdkFailure(new ApiError(0, ApiError.InvalidResponseCode, r, rpc + " sent no avatarAssetId"));
            }

            var id = J.Str(o, "avatarAssetId");
            var status = J.Str(o, "status") ?? (string.IsNullOrEmpty(id) ? AvatarStatus.None : AvatarStatus.Active);
            return new AvatarSelection(userId, id, J.Bool(o, "changed"), status, J.Str(o, "storedAssetId") ?? id, J.Time(o, "updatedAt"));
        }

        private static async Task Account(ApiClient c, Func<ISession, Task> call)
        {
            var session = await c.Core.Session.EnsureAsync().ConfigureAwait(false);
            try
            {
                await call(session).ConfigureAwait(false);
            }
            catch (ApiResponseException e)
            {
                throw new NF.ApiException(NF.ErrorParser.Parse(e.Message, e.StatusCode, c.Core.Errors, c.Language), e);
            }
            catch (Exception e) when (!(e is NF.ApiException))
            {
                throw new NF.ApiException(NF.ApiError.Network(e.Message), e);
            }
        }
    }
}
