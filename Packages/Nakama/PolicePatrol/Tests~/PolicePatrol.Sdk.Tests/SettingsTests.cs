using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Settings;
using NF = NakamaFarsi.Sdk;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class SettingsTests
    {
        private const string Stored = "{\"quality\":\"high\",\"dialogueVolume\":80,\"musicVolume\":0,\"effectsVolume\":100,\"sirenVolume\":40,\"steering\":\"buttons\",\"helicopterControls\":\"advanced\",\"controlOpacity\":90,\"showVehicleExtras\":true,\"showCameraButton\":false,\"patrolWeather\":true,\"slowMotionScenes\":false,\"radarZoom\":2}";

        private static SettingsChanges First() => new SettingsChanges
        {
            Quality = SettingsQuality.High,
            DialogueVolume = 80,
            MusicVolume = 60,
            EffectsVolume = 100,
            SirenVolume = 40,
            Steering = SettingsSteering.Buttons,
            HelicopterControls = SettingsHelicopterControls.Advanced,
            ControlOpacity = 90,
            ShowVehicleExtras = true,
            ShowCameraButton = true,
            PatrolWeather = true,
            SlowMotionScenes = false,
        };

        [Fact]
        public async Task EmptyReadIsASnapshotWithoutSettings()
        {
            var t = Harness.Start();
            t.Routes["prefs_get"] = p => "{\"revision\":0,\"settings\":null}";
            var r = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.True(r.IsSuccess);
            Assert.NotNull(r.Data);
            Assert.Equal(0, r.Data.Revision);
            Assert.False(r.Data.Exists);
            Assert.Null(r.Data.Settings);
            Assert.Equal("prefs_get", t.Calls[^1].Id);
        }

        [Theory]
        [InlineData("")]
        [InlineData("{}")]
        [InlineData("{\"revision\":0}")]
        [InlineData("{\"revision\":\"1\",\"settings\":null}")]
        [InlineData("{\"revision\":1,\"settings\":[1]}")]
        [InlineData("[]")]
        public async Task MissingSnapshotIsAnInvalidResponse(string body)
        {
            var t = Harness.Start();
            t.Routes["prefs_get"] = p => body;
            var r = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.False(r.IsSuccess);
            Assert.Equal(ApiError.InvalidResponseCode, r.Error.Code);
            Assert.False(SettingsProvider.IsRetryable(r.Error));
        }

        [Fact]
        public async Task ReadIsTyped()
        {
            var t = Harness.Start();
            t.Routes["prefs_get"] = p => "{\"revision\":2,\"settings\":" + Stored + "}";
            var r = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            var s = r.Data.Settings;
            Assert.Equal(2, r.Data.Revision);
            Assert.Equal(SettingsQuality.High, s.Quality);
            Assert.Equal(0, s.MusicVolume);
            Assert.Equal(80, s.DialogueVolume);
            Assert.False(s.ShowCameraButton);
            Assert.False(s.SlowMotionScenes);
            Assert.True(s.ShowVehicleExtras);
            Assert.Equal(SettingsHelicopterControls.Advanced, s.HelicopterControls);
            Assert.Equal(2, (int)s.Extra["radarZoom"]);
            Assert.True(s.Has(SettingsKeys.MusicVolume));
        }

        [Fact]
        public async Task FirstSaveSendsAllTwelveIncludingZeroAndFalse()
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => "{\"revision\":1,\"settings\":" + JObject.Parse(p)["changes"].ToString(Newtonsoft.Json.Formatting.None) + "}";
            var changes = First();
            changes.MusicVolume = 0;
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(0, changes), cb));
            Assert.True(r.IsSuccess);
            var sent = JObject.Parse(t.Calls[^1].Payload);
            Assert.Equal(0, (long)sent["expectedRevision"]);
            var c = (JObject)sent["changes"];
            Assert.Equal(12, c.Count);
            Assert.Equal(JTokenType.Integer, c["musicVolume"].Type);
            Assert.Equal(0, (int)c["musicVolume"]);
            Assert.Equal(JTokenType.Boolean, c["slowMotionScenes"].Type);
            Assert.False((bool)c["slowMotionScenes"]);
            Assert.Equal("advanced", (string)c["helicopterControls"]);
            Assert.Equal(1, r.Data.Revision);
            Assert.Equal(0, r.Data.Settings.MusicVolume);
        }

        [Fact]
        public async Task PatchSendsOnlyTheChangedFields()
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => "{\"revision\":2,\"settings\":" + Stored + "}";
            var patch = new SettingsChanges { MusicVolume = 0, ShowCameraButton = false };
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, patch), cb));
            var sent = JObject.Parse(t.Calls[^1].Payload);
            Assert.Equal(1, (long)sent["expectedRevision"]);
            Assert.Equal("{\"musicVolume\":0,\"showCameraButton\":false}", sent["changes"].ToString(Newtonsoft.Json.Formatting.None));
            Assert.Equal(2, r.Data.Revision);
            Assert.Equal(SettingsQuality.High, r.Data.Settings.Quality);
            Assert.False(new SettingsChanges().ToJson().HasValues);
            Assert.True(new SettingsChanges().IsEmpty);
        }

        [Fact]
        public void DefaultsAndCopyCoverEveryField()
        {
            var d = SettingsChanges.Defaults().ToJson();
            Assert.Equal(12, d.Count);
            Assert.Equal("medium", (string)d["quality"]);
            Assert.Equal("basic", (string)d["helicopterControls"]);
            Assert.False((bool)d["showVehicleExtras"]);
            Assert.Equal(100, (int)d["controlOpacity"]);
            var copy = SettingsChanges.From(new SettingsValues(JObject.Parse(Stored))).ToJson();
            Assert.Equal(12, copy.Count);
            Assert.Equal(0, (int)copy["musicVolume"]);
            var withExtra = new SettingsChanges { MusicVolume = 3 };
            withExtra.Extra["radarZoom"] = 4;
            withExtra.Extra["musicVolume"] = 99;
            Assert.Equal("{\"musicVolume\":3,\"radarZoom\":4}", withExtra.ToJson().ToString(Newtonsoft.Json.Formatting.None));
        }

        [Fact]
        public async Task ConflictCarriesTheLatestSnapshot()
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => new NF.RpcServerException("{\"code\":\"PREFS_REVISION_CONFLICT\",\"status\":409,\"message\":\"changed\",\"meta\":{\"revision\":2,\"settings\":" + Stored + "}}", 409);
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, new SettingsChanges { MusicVolume = 30 }), cb));
            Assert.False(r.IsSuccess);
            Assert.Null(r.Data);
            Assert.True(SettingsProvider.IsConflict(r.Error));
            Assert.False(SettingsProvider.IsValidation(r.Error));
            Assert.False(SettingsProvider.IsRetryable(r.Error));
            var latest = SettingsProvider.Latest(r.Error);
            Assert.Equal(2, latest.Revision);
            Assert.Equal(0, latest.Settings.MusicVolume);
        }

        [Fact]
        public async Task LosingFirstUploadSeesTheWinner()
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => new NF.RpcServerException("{\"code\":\"PREFS_REVISION_CONFLICT\",\"status\":409,\"meta\":{\"revision\":1,\"settings\":" + Stored + "}}", 409);
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(0, First()), cb));
            Assert.Equal(SettingsErrorCodes.RevisionConflict, r.Error.Code);
            Assert.Equal(1, SettingsProvider.Latest(r.Error).Revision);
            Assert.Null(SettingsProvider.Latest(new ApiError(400, SettingsErrorCodes.OutOfRange, null, "x")));
        }

        [Theory]
        [InlineData("PREFS_OUT_OF_RANGE", "sirenVolume")]
        [InlineData("PREFS_INVALID_VALUE", "helicopterControls")]
        [InlineData("PREFS_INVALID_TYPE", "musicVolume")]
        [InlineData("PREFS_NULL_VALUE", "patrolWeather")]
        [InlineData("PREFS_UNKNOWN_FIELD", "masterVolume")]
        [InlineData("PREFS_FIELD_MISSING", "dialogueVolume")]
        public async Task ValidationNamesTheField(string code, string field)
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => new NF.RpcServerException("{\"code\":\"" + code + "\",\"status\":400,\"field\":\"" + field + "\",\"meta\":{\"field\":\"" + field + "\"}}", 400);
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, new SettingsChanges { SirenVolume = 101 }), cb));
            Assert.Equal(code, r.Error.Code);
            Assert.Equal(field, r.Error.Field);
            Assert.True(SettingsProvider.IsValidation(r.Error));
            Assert.False(SettingsProvider.IsConflict(r.Error));
            Assert.False(SettingsProvider.IsRetryable(r.Error));
            Assert.False(SettingsProvider.IsSessionExpired(r.Error));
        }

        [Fact]
        public async Task RetryAfterIsKept()
        {
            var t = Harness.Start();
            t.Routes["prefs_save"] = p => new NF.RpcServerException("{\"code\":\"TOO_MANY_REQUESTS\",\"status\":429,\"retryAfterSeconds\":7}", 429);
            var r = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, new SettingsChanges { MusicVolume = 1 }), cb));
            Assert.Equal(7, r.Error.RetryAfterSeconds);
            Assert.True(SettingsProvider.IsRetryable(r.Error));
            Assert.False(SettingsProvider.IsValidation(r.Error));
        }

        [Fact]
        public async Task SyncOffAndServerErrorsAreKeptApart()
        {
            var t = Harness.Start();
            t.Routes["prefs_get"] = p => new NF.RpcServerException("{\"code\":\"PREFS_SYNC_OFF\",\"status\":403}", 403);
            var r = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.True(SettingsProvider.IsSyncOff(r.Error));
            Assert.False(SettingsProvider.IsRetryable(r.Error));
            t.Routes["prefs_get"] = p => new NF.RpcServerException("{\"code\":\"INTERNAL_ERROR\",\"status\":500}", 500);
            r = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.True(SettingsProvider.IsRetryable(r.Error));
            Assert.True(SettingsProvider.IsSessionExpired(new ApiError(401, "UNAUTHORIZED", null, "expired")));
            Assert.True(SettingsProvider.IsRetryable(new ApiError(0, ApiError.NetworkErrorCode, null, "offline")));
        }

        [Fact]
        public async Task EachCallCompletesOnce()
        {
            var t = Harness.Start();
            t.Routes["prefs_get"] = p => "{\"revision\":0,\"settings\":null}";
            var count = 0;
            var done = new TaskCompletionSource<bool>();
            SettingsProvider.Get(_ =>
            {
                Interlocked.Increment(ref count);
                done.TrySetResult(true);
            });
            await done.Task;
            await Task.Delay(200);
            Assert.Equal(1, count);
            PolicePatrolSdk.Shutdown();
            ApiResult<SettingsSnapshot> off = null;
            SettingsProvider.Save(new SettingsSaveRequest(0, First()), x => off = x);
            Assert.Equal(ApiError.NotInitializedCode, off.Error.Code);
        }
    }
}
