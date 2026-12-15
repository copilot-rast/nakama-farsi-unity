using System;
using System.Threading.Tasks;
using NakamaFarsi.Sdk;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Auth;
using PolicePatrol.Sdk.Users;
using Xunit;
using NF = NakamaFarsi.Sdk;

namespace PolicePatrol.Sdk.Tests
{
    public class AvatarTests
    {
        private const string Boy = "c2ce7cdc-fc33-466b-94b3-5cf09c709b16";

        [Fact]
        public async Task GetMeFillsAvatarIdFromAccountMe()
        {
            var t = Harness.Start();
            t.Routes["account_me"] = p => "{\"id\":\"u-1\",\"username\":\"pilot\",\"isGuest\":false,\"avatarUrl\":\"\",\"avatarAssetId\":\"" + Boy + "\",\"createdAt\":\"2026-12-15T08:00:00Z\"}";
            var r = await Harness.Call<CurrentUser>(ProfileProvider.GetMe);
            Assert.True(r.IsSuccess, r.Error?.Code);
            Assert.Equal(Boy, r.Data.AvatarId);
        }

        [Theory]
        [InlineData("{\"id\":\"u-1\",\"avatarAssetId\":null}")]
        [InlineData("{\"id\":\"u-1\"}")]
        public async Task NoSelectionIsNull(string body)
        {
            var t = Harness.Start();
            t.Routes["account_me"] = p => body;
            var r = await Harness.Call<CurrentUser>(ProfileProvider.GetMe);
            Assert.True(r.IsSuccess);
            Assert.Null(r.Data.AvatarId);
        }

        [Fact]
        public async Task SetSendsTheIdAndKeepsTheCaller()
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_set"] = p => "{\"avatarAssetId\":\"" + Boy + "\",\"changed\":true,\"updatedAt\":\"2026-12-15T08:00:00Z\"}";
            var r = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(" " + Boy.ToUpperInvariant() + " ", cb));
            Assert.True(r.IsSuccess, r.Error?.Code);
            Assert.Equal(Boy.ToUpperInvariant(), (string)JObject.Parse(t.Calls[^1].Payload)["avatarAssetId"]);
            Assert.Equal("u-1", r.Data.UserId);
            Assert.Equal(Boy, r.Data.AvatarId);
            Assert.True(r.Data.Changed);
            Assert.True(r.Data.HasAvatar);
            Assert.Equal(AvatarStatus.Active, r.Data.Status);
            Assert.Equal(new DateTimeOffset(2026, 12, 15, 8, 0, 0, TimeSpan.Zero), r.Data.UpdatedAt);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("  ")]
        public async Task ClearSendsNull(string id)
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_set"] = p => "{\"avatarAssetId\":null,\"changed\":false,\"updatedAt\":null}";
            var r = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(id, cb));
            Assert.True(r.IsSuccess);
            var sent = JObject.Parse(t.Calls[^1].Payload);
            Assert.Equal(JTokenType.Null, sent["avatarAssetId"].Type);
            Assert.Null(r.Data.AvatarId);
            Assert.False(r.Data.HasAvatar);
            Assert.Equal(AvatarStatus.None, r.Data.Status);
        }

        [Fact]
        public async Task GetReadsRetiredState()
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_get"] = p => "{\"avatarAssetId\":null,\"status\":\"retired\",\"storedAssetId\":\"" + Boy + "\",\"updatedAt\":\"2026-12-15T08:00:00Z\"}";
            var r = await Harness.Call<AvatarSelection>(ProfileProvider.GetAvatar);
            Assert.True(r.IsSuccess);
            Assert.Null(r.Data.AvatarId);
            Assert.True(r.Data.IsRetired);
            Assert.Equal(Boy, r.Data.StoredAvatarId);
        }

        [Theory]
        [InlineData("{}")]
        [InlineData("[]")]
        [InlineData("{\"changed\":true}")]
        public async Task MissingFieldIsAnInvalidResponse(string body)
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_set"] = p => body;
            var r = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(Boy, cb));
            Assert.False(r.IsSuccess);
            Assert.Equal(ApiError.InvalidResponseCode, r.Error.Code);
        }

        [Theory]
        [InlineData(AvatarErrorCodes.NotFound, 404)]
        [InlineData(AvatarErrorCodes.NotAvailable, 403)]
        [InlineData(AvatarErrorCodes.InvalidId, 400)]
        [InlineData(AvatarErrorCodes.GuestNotAllowed, 403)]
        [InlineData(AvatarErrorCodes.ChangesOff, 403)]
        public async Task ServerRefusalsKeepTheirCode(string code, int status)
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_set"] = p => new NF.RpcServerException("{\"code\":\"" + code + "\",\"status\":" + status + ",\"field\":\"avatarAssetId\",\"meta\":{\"assetId\":\"x\"}}", status);
            var r = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar("x", cb));
            Assert.False(r.IsSuccess);
            Assert.Equal(code, r.Error.Code);
            Assert.Equal(status, r.Error.Status);
            Assert.Equal(code != AvatarErrorCodes.GuestNotAllowed && code != AvatarErrorCodes.ChangesOff, ProfileProvider.IsUnavailableAvatar(r.Error));
        }

        [Fact]
        public async Task PublicAvatarsAndProfile()
        {
            var t = Harness.Start();
            t.Routes["pp_avatar_get"] = p => "{\"items\":[{\"userId\":\"u-2\",\"avatarAssetId\":\"" + Boy + "\"},{\"userId\":\"u-3\",\"avatarAssetId\":null}]}";
            t.Routes["social_profile"] = p => "{\"userId\":\"u-2\",\"username\":\"rider\",\"displayName\":\"Sara\",\"avatarAssetId\":\"" + Boy + "\",\"createdAt\":\"2026-12-01T00:00:00Z\"}";
            var list = await Harness.Call<PublicAvatar[]>(cb => ProfileProvider.GetAvatars(new[] { "u-2", "u-3" }, cb));
            Assert.True(list.IsSuccess, list.Error?.Code);
            Assert.Equal(new JArray("u-2", "u-3").ToString(), JObject.Parse(t.Calls[^1].Payload)["userIds"].ToString());
            Assert.Equal(Boy, list.Data[0].AvatarId);
            Assert.False(list.Data[1].HasAvatar);
            var p = await Harness.Call<PublicProfile>(cb => ProfileProvider.GetPublic("u-2", cb));
            Assert.True(p.IsSuccess, p.Error?.Code);
            Assert.Equal("u-2", p.Data.Id);
            Assert.Equal("Sara", p.Data.Name);
            Assert.Equal(Boy, p.Data.AvatarId);
        }
    }

    public sealed class AvatarServerFactAttribute : FactAttribute
    {
        public AvatarServerFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NF_IT_URL")) || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NF_IT_AVATAR_ID")))
            {
                Skip = "set NF_IT_URL, NF_IT_KEY and NF_IT_AVATAR_ID (an active Avatar card on that server) to run against a local Police Patrol server";
            }
        }
    }

    public class AvatarLiveTests : IDisposable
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

        [AvatarServerFact]
        public async Task SetReadBackRepeatRefuseAndClear()
        {
            var id = Environment.GetEnvironmentVariable("NF_IT_AVATAR_ID");
            await SignIn("avatar-sdk-a-" + Guid.NewGuid().ToString("N"));
            var me = await Harness.Call<CurrentUser>(ProfileProvider.GetMe);
            Assert.True(me.IsSuccess, me.Error?.Code);
            Assert.Null(me.Data.AvatarId);

            var set = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(id.ToUpperInvariant(), cb));
            Assert.True(set.IsSuccess, set.Error?.Code);
            Assert.Equal(id, set.Data.AvatarId);
            Assert.True(set.Data.Changed);
            Assert.Equal(me.Data.Id, set.Data.UserId);

            var again = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(id, cb));
            Assert.False(again.Data.Changed);

            me = await Harness.Call<CurrentUser>(ProfileProvider.GetMe);
            Assert.Equal(id, me.Data.AvatarId);

            var bad = await Harness.Call<AvatarSelection>(cb => ProfileProvider.SetAvatar(Guid.NewGuid().ToString(), cb));
            Assert.Equal(AvatarErrorCodes.NotFound, bad.Error?.Code);
            Assert.Equal(404, bad.Error.Status);
            Assert.True(ProfileProvider.IsUnavailableAvatar(bad.Error));

            var first = me.Data.Id;
            await SignIn("avatar-sdk-b-" + Guid.NewGuid().ToString("N"));
            var other = await Harness.Call<PublicAvatar[]>(cb => ProfileProvider.GetAvatars(new[] { first }, cb));
            Assert.True(other.IsSuccess, other.Error?.Code);
            Assert.Equal(id, other.Data[0].AvatarId);
            var mine = await Harness.Call<CurrentUser>(ProfileProvider.GetMe);
            Assert.Null(mine.Data.AvatarId);

            var cleared = await Harness.Call<AvatarSelection>(ProfileProvider.ClearAvatar);
            Assert.True(cleared.IsSuccess, cleared.Error?.Code);
            Assert.Null(cleared.Data.AvatarId);
            Assert.False(cleared.Data.Changed);
        }
    }
}
