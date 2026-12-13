using System;
using System.Threading.Tasks;
using NakamaFarsi.Sdk;
using PolicePatrol.Sdk.Auth;
using PolicePatrol.Sdk.Settings;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public sealed class SettingsServerFactAttribute : FactAttribute
    {
        public SettingsServerFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NF_IT_URL")))
            {
                Skip = "set NF_IT_URL (and NF_IT_KEY) to run against a local Police Patrol server with the prefs plugin";
            }
        }
    }

    public class SettingsLiveTests : IDisposable
    {
        public void Dispose() => PolicePatrolSdk.Shutdown();

        private static async Task SignIn(string device)
        {
            PolicePatrolSdk.Shutdown();
            var options = new SdkOptions(Environment.GetEnvironmentVariable("NF_IT_URL"), "it", false, 15, "fa")
            {
                ServerKey = Environment.GetEnvironmentVariable("NF_IT_KEY") ?? "defaultkey",
                UseSocket = false,
                DeviceId = device,
            };
            PolicePatrolSdk.Initialize(options, new NakamaFarsiClient(PolicePatrolSdk.CoreOptions(options)));
            var login = await Harness.Call<LoginResponse>(cb => AuthProvider.DeviceIdLogin(device, cb));
            Assert.True(login.IsSuccess, login.Error?.Code);
        }

        [SettingsServerFact]
        public async Task EmptyReadCreatePatchReadBackAndConflict()
        {
            var phoneA = "prefs-sdk-a-" + Guid.NewGuid().ToString("N");
            await SignIn(phoneA);
            var empty = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.True(empty.IsSuccess, empty.Error?.Code);
            Assert.Equal(0, empty.Data.Revision);
            Assert.False(empty.Data.Exists);

            var first = new SettingsChanges
            {
                Quality = SettingsQuality.High, DialogueVolume = 80, MusicVolume = 60, EffectsVolume = 100, SirenVolume = 40,
                Steering = SettingsSteering.Buttons, HelicopterControls = SettingsHelicopterControls.Advanced, ControlOpacity = 90,
                ShowVehicleExtras = true, ShowCameraButton = true, PatrolWeather = true, SlowMotionScenes = false,
            };
            var created = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(0, first), cb));
            Assert.True(created.IsSuccess, created.Error?.Code);
            Assert.Equal(1, created.Data.Revision);

            var patched = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, new SettingsChanges { MusicVolume = 0, ShowCameraButton = false }), cb));
            Assert.True(patched.IsSuccess, patched.Error?.Code);
            Assert.Equal(2, patched.Data.Revision);

            var back = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            var s = back.Data.Settings;
            Assert.Equal(2, back.Data.Revision);
            Assert.Equal(SettingsQuality.High, s.Quality);
            Assert.Equal(0, s.MusicVolume);
            Assert.False(s.ShowCameraButton);
            Assert.False(s.SlowMotionScenes);
            Assert.Equal(SettingsHelicopterControls.Advanced, s.HelicopterControls);
            Assert.Equal(40, s.SirenVolume);

            var stale = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(1, new SettingsChanges { MusicVolume = 30 }), cb));
            Assert.True(SettingsProvider.IsConflict(stale.Error), stale.Error?.Code);
            var latest = SettingsProvider.Latest(stale.Error);
            Assert.Equal(2, latest.Revision);
            Assert.Equal(0, latest.Settings.MusicVolume);

            var bad = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(2, new SettingsChanges { SirenVolume = 101, MusicVolume = 5 }), cb));
            Assert.True(SettingsProvider.IsValidation(bad.Error), bad.Error?.Code);
            Assert.Equal(SettingsErrorCodes.OutOfRange, bad.Error.Code);
            Assert.Equal(SettingsKeys.SirenVolume, bad.Error.Field);

            await SignIn("prefs-sdk-b-" + Guid.NewGuid().ToString("N"));
            var other = await Harness.Call<SettingsSnapshot>(SettingsProvider.Get);
            Assert.False(other.Data.Exists);
            var lost = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(0, SettingsChanges.Defaults()), cb));
            Assert.True(lost.IsSuccess, lost.Error?.Code);
            var second = await Harness.Call<SettingsSnapshot>(cb => SettingsProvider.Save(new SettingsSaveRequest(0, first), cb));
            Assert.True(SettingsProvider.IsConflict(second.Error));
            Assert.Equal(SettingsQuality.Medium, SettingsProvider.Latest(second.Error).Settings.Quality);
        }
    }
}
