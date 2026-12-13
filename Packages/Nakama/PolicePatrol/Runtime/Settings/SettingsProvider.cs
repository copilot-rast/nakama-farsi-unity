using System;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Settings
{
    public static class SettingsProvider
    {
        public static void Get(Action<ApiResult<SettingsSnapshot>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var r = await c.Rpc("prefs_get", new JObject(), true).ConfigureAwait(false);
                return Snapshot(r) ?? throw new SdkFailure(new ApiError(0, ApiError.InvalidResponseCode, r, "prefs_get sent no settings snapshot"));
            }, null, "prefs_get");

        public static void Save(SettingsSaveRequest request, Action<ApiResult<SettingsSnapshot>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                if (request == null)
                {
                    throw new ArgumentNullException(nameof(request));
                }

                var r = await c.Rpc("prefs_save", request.ToJson(), false).ConfigureAwait(false);
                return Snapshot(r) ?? throw new SdkFailure(new ApiError(0, ApiError.InvalidResponseCode, r, "prefs_save sent no settings snapshot"));
            }, null, "prefs_save");

        public static SettingsSnapshot Latest(ApiError error) =>
            error != null && error.Code == SettingsErrorCodes.RevisionConflict ? Snapshot(error.Meta) : null;

        public static bool IsConflict(ApiError error) => error?.Code == SettingsErrorCodes.RevisionConflict;

        public static bool IsValidation(ApiError error) =>
            error != null && error.Status == 400 && error.Code != null && error.Code.StartsWith("PREFS_", StringComparison.Ordinal);

        public static bool IsSessionExpired(ApiError error) => error?.Code == SettingsErrorCodes.SessionExpired || error?.Status == 401;

        public static bool IsSyncOff(ApiError error) => error?.Code == SettingsErrorCodes.SyncOff;

        public static bool IsRetryable(ApiError error) =>
            error != null && (error.IsNetworkError || error.Status == 408 || error.Status == 429 || error.Status >= 500 || error.RetryAfterSeconds.HasValue);

        internal static SettingsSnapshot Snapshot(JToken t)
        {
            if (!(t is JObject o) || !(o["revision"] is JValue rev) || rev.Type != JTokenType.Integer)
            {
                return null;
            }

            var s = o["settings"];
            if (s == null)
            {
                return null;
            }

            if (s.Type == JTokenType.Null)
            {
                return new SettingsSnapshot((long)rev, null);
            }

            return s is JObject settings ? new SettingsSnapshot((long)rev, new SettingsValues((JObject)settings.DeepClone())) : null;
        }
    }
}
