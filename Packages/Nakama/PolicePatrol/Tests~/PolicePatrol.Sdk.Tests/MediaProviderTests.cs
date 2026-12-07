using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NakamaFarsi.Sdk.Media;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Media;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class MediaProviderTests
    {
        private sealed class NoDownloads : IMediaDownloader
        {
            public Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct) =>
                throw new System.Net.Http.HttpRequestException("offline");
        }

        [Fact]
        public async Task FacadeCallsTheMediaRpcsThroughTheCoreClient()
        {
            var t = Harness.Start();
            PolicePatrolSdk.Client.Core.UseMedia(new MediaOptions { Platform = "android", AppVersion = "1.4.0" }, new MemoryMediaStorage(), new NoDownloads());
            var position = new JObject
            {
                ["positionId"] = "highway_banner_1",
                ["version"] = "12-a",
                ["sizeClass"] = "large",
                ["mediaClass"] = "image",
                ["rotation"] = "sequential",
                ["offlinePolicy"] = "force_online",
                ["cacheSeconds"] = 0,
                ["contents"] = new JArray(new JObject { ["name"] = "ad_tea_2026", ["mediaClass"] = "image", ["version"] = 3 }),
                ["selected"] = "ad_tea_2026",
            };
            t.Routes["publication_media_position"] = p => new JObject { ["positionId"] = "highway_banner_1", ["version"] = "12-a", ["unchanged"] = false, ["position"] = position, ["selected"] = "ad_tea_2026" }.ToString();
            t.Routes["publication_media_click"] = p => "{\"counted\":true,\"content\":\"ad_tea_2026\",\"action\":{\"type\":\"url\",\"url\":\"https://example.com\"}}";

            var r = await Harness.Call<MediaPositionResult>(cb => MediaProvider.GetByPositionId("highway_banner_1", cb));
            Assert.True(r.IsSuccess);
            Assert.Equal("ad_tea_2026", r.Data.Selected);
            Assert.Equal("android", (string)JObject.Parse(t.Calls.Find(c => c.Id == "publication_media_position").Payload)["platform"]);

            var click = await Harness.Call<MediaClickResult>(cb => MediaProvider.ReportClick("highway_banner_1", "ad_tea_2026", cb));
            Assert.True(click.Data.Counted);
            Assert.Equal("https://example.com", click.Data.Action.Url);

            t.Routes["publication_media_position"] = p => new NakamaFarsi.Sdk.RpcServerException("{\"code\":\"BANNER_LIST_NOT_FOUND\",\"message\":\"gone\"}", 404);
            var gone = await Harness.Call<MediaPositionResult>(cb => MediaProvider.GetByPositionId("highway_banner_1", cb));
            Assert.False(gone.IsSuccess);
            Assert.Null(MediaProvider.Client.Cache.GetPosition("highway_banner_1"));
        }
    }
}
