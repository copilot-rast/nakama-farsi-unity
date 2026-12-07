using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NakamaFarsi.Sdk.Media;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Content;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class ContentProviderTests
    {
        private sealed class NoDownloads : IMediaDownloader
        {
            public Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct) =>
                throw new System.Net.Http.HttpRequestException("offline");
        }

        [Fact]
        public async Task FacadeCallsTheContentRpcsThroughTheCoreClient()
        {
            var t = Harness.Start();
            PolicePatrolSdk.Client.Core.UseMedia(new MediaOptions { Platform = "android", AppVersion = "1.4.0" }, new MemoryMediaStorage(), new NoDownloads());
            const string teaId = "5b0c7a2e-1f4d-4c1b-9a51-0d7e3c2b8f10";
            var content = new JObject { ["contentId"] = teaId, ["title"] = "ad_tea", ["label"] = "Tea ad", ["mediaClass"] = "image", ["version"] = 3 };
            t.Routes["publication_collection_item"] = p => new JObject
            {
                ["collectionId"] = "banner_small_1",
                ["collectionVersion"] = "12-a",
                ["mode"] = "random",
                ["index"] = 0,
                ["count"] = 1,
                ["contentId"] = teaId,
                ["title"] = "ad_tea",
                ["contentVersion"] = 3,
                ["unchanged"] = false,
                ["content"] = content,
            }.ToString();
            t.Routes["publication_content_click"] = p => "{\"counted\":true,\"contentId\":\"" + teaId + "\",\"title\":\"ad_tea\",\"action\":{\"type\":\"url\",\"url\":\"https://example.com\"}}";
            t.Routes["publication_content_get"] = p => new JObject { ["contentId"] = teaId, ["title"] = "ad_tea", ["version"] = 3, ["unchanged"] = true }.ToString();

            var r = await Harness.Call<CollectionItemResult>(cb => ContentProvider.GetCollectionItem("banner_small_1", CollectionItemMode.Random, cb));
            Assert.True(r.IsSuccess);
            Assert.Equal(teaId, r.Data.ContentId);
            Assert.Equal("ad_tea", r.Data.Title);
            var body = JObject.Parse(t.Calls.Find(c => c.Id == "publication_collection_item").Payload);
            Assert.Equal("android", (string)body["platform"]);
            Assert.Equal("random", (string)body["mode"]);

            var byTitle = await Harness.Call<ContentResult>(cb => ContentProvider.GetContentByTitle("ad_tea", cb));
            Assert.True(byTitle.IsSuccess);
            Assert.Equal(teaId, byTitle.Data.ContentId);
            Assert.Equal("Tea ad", byTitle.Data.Content.Label);
            var get = JObject.Parse(t.Calls.Find(c => c.Id == "publication_content_get").Payload);
            Assert.Equal("ad_tea", (string)get["title"]);
            Assert.Equal(3, (int)get["knownVersion"]);

            var click = await Harness.Call<ContentClickResult>(cb => ContentProvider.ReportClickByTitle("banner_small_1", "ad_tea", cb));
            Assert.True(click.Data.Counted);
            Assert.Equal(teaId, click.Data.ContentId);
            Assert.Equal("ad_tea", (string)JObject.Parse(t.Calls.FindLast(c => c.Id == "publication_content_click").Payload)["title"]);
            Assert.Equal("https://example.com", click.Data.Action.Url);

            t.Routes["publication_collection_get"] = p => new NakamaFarsi.Sdk.RpcServerException("{\"code\":\"COLLECTION_NOT_FOUND\",\"message\":\"gone\"}", 404);
            var gone = await Harness.Call<CollectionResult>(cb => ContentProvider.GetCollection("banner_small_1", cb));
            Assert.False(gone.IsSuccess);
            Assert.Equal("COLLECTION_NOT_FOUND", gone.Error.Code);
        }
    }
}
