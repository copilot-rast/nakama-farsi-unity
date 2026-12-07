using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NakamaFarsi.Sdk.Media;
using Newtonsoft.Json.Linq;
using Xunit;

namespace NakamaFarsi.Sdk.Tests
{
    internal sealed class FakeDownloader : IMediaDownloader
    {
        public Dictionary<string, byte[]> Files { get; } = new Dictionary<string, byte[]>();

        public List<string> Urls { get; } = new List<string>();

        public async Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct)
        {
            Urls.Add(url);
            if (!Files.TryGetValue(url, out var data))
            {
                throw new HttpRequestException("no route to " + url);
            }

            await target.WriteAsync(data, 0, data.Length, ct);
        }
    }

    public class MediaTests
    {
        private const string Base = "https://pp.example.com:443";

        private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

        private sealed class Rig
        {
            public FakeCaller Caller { get; } = new FakeCaller();
            public MemoryMediaStorage Storage { get; } = new MemoryMediaStorage();
            public FakeDownloader Downloader { get; } = new FakeDownloader();
            public FakeClock Clock { get; } = new FakeClock();
            public MediaClient Client { get; }

            public Rig(MediaOptions options = null)
            {
                Client = new MediaClient(Caller, options ?? new MediaOptions { Platform = "android", AppVersion = "1.4.0" }, Storage, Downloader, Clock, null, Base) { Random = new Random(7) };
            }

            public JObject File(string contentId, string size = "large", string mime = "image/png")
            {
                var data = Bytes("file-" + contentId + "-" + size);
                var sha = MediaRules.Sha256Hex(data);
                var url = "/v2/content/media/" + sha + (mime == "video/mp4" ? ".mp4" : ".png");
                Downloader.Files[Base + url] = data;
                return new JObject { ["size"] = size, ["url"] = url, ["sha256"] = sha, ["bytes"] = data.Length, ["mime"] = mime, ["width"] = 64, ["height"] = 32, ["exactSize"] = true };
            }

            public JObject Content(string contentId, long version = 1, string kind = "image", string title = null)
            {
                var file = File(contentId + "-" + version);
                return new JObject
                {
                    ["contentId"] = contentId,
                    ["title"] = title ?? contentId,
                    ["label"] = "Label " + (title ?? contentId),
                    ["mediaClass"] = kind,
                    ["version"] = version,
                    ["file"] = file,
                    ["files"] = new JObject { ["large"] = file },
                    ["action"] = new JObject { ["type"] = "url", ["url"] = "https://example.com/" + contentId },
                };
            }

            public JObject Collection(string id, string version, string policy = "offline_allowed", string rotation = "sequential", int cacheSeconds = 3600, params JObject[] items) =>
                new JObject
                {
                    ["collectionId"] = id,
                    ["name"] = id,
                    ["version"] = version,
                    ["mediaClass"] = "image",
                    ["sizeClass"] = "",
                    ["rotation"] = rotation,
                    ["offlinePolicy"] = policy,
                    ["cacheSeconds"] = cacheSeconds,
                    ["items"] = new JArray(items.Cast<object>().ToArray()),
                };

            public void FullCollection(JObject c) =>
                Caller.Answers.Enqueue(new JObject { ["collectionId"] = c["collectionId"], ["version"] = c["version"], ["unchanged"] = false, ["collection"] = c }.ToString());

            public void SameCollection(string id, string version) =>
                Caller.Answers.Enqueue(new JObject { ["collectionId"] = id, ["version"] = version, ["unchanged"] = true }.ToString());

            public void Item(string collectionId, JObject content, int index = 0, int count = 1, string mode = "random") =>
                Caller.Answers.Enqueue(new JObject
                {
                    ["collectionId"] = collectionId,
                    ["collectionVersion"] = "12-a",
                    ["mode"] = mode,
                    ["index"] = index,
                    ["count"] = count,
                    ["contentId"] = content["contentId"],
                    ["contentVersion"] = content["version"],
                    ["unchanged"] = false,
                    ["content"] = content,
                }.ToString());

            public void SameItem(string collectionId, string contentId, long version, int index = 0) =>
                Caller.Answers.Enqueue(new JObject
                {
                    ["collectionId"] = collectionId,
                    ["collectionVersion"] = "12-a",
                    ["mode"] = "random",
                    ["index"] = index,
                    ["count"] = 2,
                    ["contentId"] = contentId,
                    ["contentVersion"] = version,
                    ["unchanged"] = true,
                }.ToString());

            public void NetworkDown() => Caller.Answers.Enqueue(new ApiException(ApiError.Network("offline")));

            public JObject Payload(int i) => JObject.Parse(Caller.Calls[i].Payload);
        }

        [Fact]
        public async Task ContentIsDownloadedOnceBySha256AndServedFromCacheWhenUnchanged()
        {
            var rig = new Rig();
            var c = rig.Content("cinematic_ch1", 3);
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "cinematic_ch1", ["version"] = 3, ["unchanged"] = false, ["content"] = c }.ToString());
            var first = await rig.Client.GetContentAsync("cinematic_ch1");
            Assert.Equal("publication_content_get", rig.Caller.Calls[0].Id);
            Assert.Null(rig.Payload(0)["knownVersion"]);
            Assert.Equal("android", (string)rig.Payload(0)["platform"]);
            Assert.Equal("1.4.0", (string)rig.Payload(0)["version"]);
            Assert.Equal(ContentSource.Server, first.Source);
            Assert.Equal("memory/" + (string)c["file"]["sha256"] + ".png", first.LocalPath);
            Assert.Equal(Base + (string)c["file"]["url"], rig.Downloader.Urls.Single());

            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "cinematic_ch1", ["version"] = 3, ["unchanged"] = true }.ToString());
            var second = await rig.Client.GetContentAsync("cinematic_ch1");
            Assert.Equal(3, (int)rig.Payload(1)["knownVersion"]);
            Assert.Equal(ContentSource.ServerUnchanged, second.Source);
            Assert.True(second.IsReady);
            Assert.Single(rig.Downloader.Urls);

            rig.NetworkDown();
            var offline = await rig.Client.GetContentAsync("cinematic_ch1");
            Assert.Equal(ContentSource.OfflineCache, offline.Source);
            Assert.True(offline.IsReady);

            rig.Caller.Answers.Enqueue(new ApiException(new ApiError("CONTENT_NOT_AVAILABLE", 404, "not live")));
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetContentAsync("cinematic_ch1"));
            Assert.Null(rig.Client.Cache.GetContent("cinematic_ch1"));
        }

        private const string TeaId = "5b0c7a2e-1f4d-4c1b-9a51-0d7e3c2b8f10";

        [Fact]
        public async Task ContentByTitleSendsTheTitleAndIsCachedUnderBothKeys()
        {
            var rig = new Rig();
            var c = rig.Content(TeaId, 3, title: "teaser_game_start");
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = TeaId, ["title"] = "teaser_game_start", ["version"] = 3, ["unchanged"] = false, ["content"] = c }.ToString());
            var first = await rig.Client.GetContentByTitleAsync("teaser_game_start");
            Assert.Equal("teaser_game_start", (string)rig.Payload(0)["title"]);
            Assert.Null(rig.Payload(0)["contentId"]);
            Assert.Null(rig.Payload(0)["knownVersion"]);
            Assert.Equal(TeaId, first.ContentId);
            Assert.Equal("teaser_game_start", first.Title);
            Assert.Equal("Label teaser_game_start", first.Content.Label);
            Assert.Equal(TeaId, rig.Client.Cache.GetContentByTitle("teaser_game_start").Content.ContentId);
            Assert.Equal("teaser_game_start", rig.Client.Cache.GetContent(TeaId).Content.Title);

            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = TeaId, ["title"] = "teaser_game_start", ["version"] = 3, ["unchanged"] = true }.ToString());
            var byTitle = await rig.Client.GetContentByTitleAsync("teaser_game_start");
            Assert.Equal(3, (int)rig.Payload(1)["knownVersion"]);
            Assert.Equal(ContentSource.ServerUnchanged, byTitle.Source);

            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = TeaId, ["title"] = "teaser_game_start", ["version"] = 3, ["unchanged"] = true }.ToString());
            var byId = await rig.Client.GetContentAsync(TeaId);
            Assert.Equal(TeaId, (string)rig.Payload(2)["contentId"]);
            Assert.Null(rig.Payload(2)["title"]);
            Assert.Equal(3, (int)rig.Payload(2)["knownVersion"]);
            Assert.Equal(ContentSource.ServerUnchanged, byId.Source);
            Assert.Single(rig.Downloader.Urls);

            rig.NetworkDown();
            var offline = await rig.Client.GetContentByTitleAsync("teaser_game_start");
            Assert.Equal(ContentSource.OfflineCache, offline.Source);

            rig.Caller.Answers.Enqueue(new ApiException(new ApiError("CONTENT_NOT_AVAILABLE", 404, "not live")));
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetContentByTitleAsync("teaser_game_start"));
            Assert.Null(rig.Client.Cache.GetContentByTitle("teaser_game_start"));
            Assert.Null(rig.Client.Cache.GetContent(TeaId));
        }

        [Fact]
        public async Task RenamedTitleDropsTheOldAliasAndUnknownTitleIsNotCached()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = TeaId, ["version"] = 1, ["unchanged"] = false, ["content"] = rig.Content(TeaId, 1, title: "ad_tea") }.ToString());
            await rig.Client.GetContentAsync(TeaId);
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = TeaId, ["version"] = 2, ["unchanged"] = false, ["content"] = rig.Content(TeaId, 2, title: "ad_tea_new") }.ToString());
            await rig.Client.GetContentAsync(TeaId);
            Assert.Null(rig.Client.Cache.GetContentByTitle("ad_tea"));
            Assert.Equal(2, rig.Client.Cache.GetContentByTitle("ad_tea_new").Content.Version);
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetContentByTitleAsync(""));
        }

        [Fact]
        public async Task CollectionItemCarriesContentIdAndTitleAndKnownIsKeyedByContentId()
        {
            var rig = new Rig();
            rig.Item("billboard_1", rig.Content(TeaId, 3, title: "ad_tea"));
            var r = await rig.Client.GetCollectionItemAsync("billboard_1");
            Assert.Equal(TeaId, r.ContentId);
            Assert.Equal("ad_tea", r.Title);
            rig.SameItem("billboard_1", TeaId, 3);
            await rig.Client.GetCollectionItemAsync("billboard_1");
            Assert.Equal(3, (int)rig.Payload(1)["known"][TeaId]);
            Assert.Null(rig.Payload(1)["known"]["ad_tea"]);
        }

        [Fact]
        public async Task ViewsAndClicksSendContentIdOrTitle()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue(new JObject
            {
                ["counted"] = new JArray(new JObject { ["collectionId"] = "billboard_1", ["contentId"] = TeaId, ["title"] = "ad_tea", ["unique"] = true }),
                ["skipped"] = new JArray(new JObject { ["collectionId"] = "", ["contentId"] = "", ["title"] = "gone", ["reason"] = "not_available" }),
                ["day"] = "2026-12-07",
            }.ToString());
            var report = await rig.Client.ReportViewsAsync(new[]
            {
                new ContentViewItem("billboard_1", TeaId, "ad_tea"),
                ContentViewItem.ByTitle(null, "gone"),
                new ContentViewItem("billboard_1", null),
            });
            var items = (JArray)rig.Payload(0)["items"];
            Assert.Equal(2, items.Count);
            Assert.Equal(TeaId, (string)items[0]["contentId"]);
            Assert.Null(items[0]["title"]);
            Assert.Equal("gone", (string)items[1]["title"]);
            Assert.Null(items[1]["contentId"]);
            Assert.Equal("", (string)items[1]["collectionId"]);
            Assert.Equal("ad_tea", report.Counted.Single().Title);
            Assert.Equal("gone", report.Skipped.Single().Title);

            rig.Caller.Answers.Enqueue(new JObject { ["counted"] = true, ["contentId"] = TeaId, ["title"] = "ad_tea", ["action"] = new JObject { ["type"] = "url", ["url"] = "https://example.com" } }.ToString());
            var click = await rig.Client.ReportClickByTitleAsync("billboard_1", "ad_tea");
            Assert.Equal("publication_content_click", rig.Caller.Calls[1].Id);
            Assert.Equal("ad_tea", (string)rig.Payload(1)["title"]);
            Assert.Null(rig.Payload(1)["contentId"]);
            Assert.Equal(TeaId, click.ContentId);
            Assert.Equal("ad_tea", click.Title);

            rig.Caller.Answers.Enqueue(new JObject { ["counted"] = true, ["contentId"] = TeaId, ["title"] = "ad_tea" }.ToString());
            await rig.Client.ReportClickAsync("billboard_1", TeaId);
            Assert.Equal(TeaId, (string)rig.Payload(2)["contentId"]);
            Assert.Null(rig.Payload(2)["title"]);
        }

        [Fact]
        public async Task VideoSettingsAreRead()
        {
            var rig = new Rig();
            var c = rig.Content("clip", 1, "video");
            c["video"] = new JObject { ["loop"] = false, ["muted"] = false, ["volume"] = 0.5, ["aspect"] = "fill", ["playbackSpeed"] = 1.25 };
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "clip", ["version"] = 1, ["unchanged"] = false, ["content"] = c }.ToString());
            var r = await rig.Client.GetContentAsync("clip");
            Assert.False(r.Content.Video.Loop);
            Assert.False(r.Content.Video.Muted);
            Assert.Equal(0.5f, r.Content.Video.Volume);
            Assert.Equal(ContentVideoAspect.Fill, r.Content.Video.Aspect);
            Assert.Equal(1.25f, r.Content.Video.PlaybackSpeed);
            Assert.True(r.Content.Video.PlayOnVisible);
        }

        [Fact]
        public async Task UnchangedContentWithoutCacheAsksAgainForTheFullContent()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "a", ["version"] = 1, ["unchanged"] = true }.ToString());
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "a", ["version"] = 1, ["unchanged"] = false, ["content"] = rig.Content("a") }.ToString());
            var r = await rig.Client.GetContentAsync("a");
            Assert.Equal("a", r.ContentId);
            Assert.Equal(2, rig.Caller.Calls.Count);
        }

        [Fact]
        public async Task ShaMismatchDeletesTheDownloadAndReportsCorruptFile()
        {
            var rig = new Rig();
            var c = rig.Content("a");
            var good = rig.Downloader.Files[Base + (string)c["file"]["url"]];
            var bad = (byte[])good.Clone();
            bad[0] ^= 1;
            rig.Downloader.Files[Base + (string)c["file"]["url"]] = bad;
            rig.Caller.Answers.Enqueue(new JObject { ["contentId"] = "a", ["version"] = 1, ["unchanged"] = false, ["content"] = c }.ToString());
            var r = await rig.Client.GetContentAsync("a");
            Assert.False(r.IsReady);
            Assert.Equal(ContentErrorCodes.FileCorrupt, r.FileError.Code);
            Assert.Empty(rig.Storage.Files());
        }

        [Fact]
        public async Task FileWithWrongSizeOnDiskIsDownloadedAgainAndParallelRequestsShareOneDownload()
        {
            var rig = new Rig();
            var file = rig.Content("a")["file"].ToObject<ContentFile>();
            rig.Storage.Put(file.Sha256 + ".png", Bytes("short"));
            Assert.False(rig.Client.HasFile(file));
            var paths = await Task.WhenAll(rig.Client.EnsureFileAsync(file), rig.Client.EnsureFileAsync(file), rig.Client.EnsureFileAsync(file));
            Assert.All(paths, p => Assert.Equal(paths[0], p));
            Assert.Single(rig.Downloader.Urls);
            Assert.Equal(file.Bytes, rig.Storage.Length(file.Sha256 + ".png"));
        }

        [Fact]
        public async Task CollectionUsesItsVersionAndServesUnchangedFromCache()
        {
            var rig = new Rig();
            rig.FullCollection(rig.Collection("banner_small_1", "12-a", items: new[] { rig.Content("ad_tea", 3), rig.Content("ad_car") }));
            var first = await rig.Client.GetCollectionAsync("banner_small_1");
            Assert.Equal("publication_collection_get", rig.Caller.Calls[0].Id);
            Assert.Equal(string.Empty, (string)rig.Payload(0)["knownVersion"]);
            Assert.Equal(2, first.Items.Count);
            Assert.Equal(3, first.Collection.Find("ad_tea").Version);

            rig.SameCollection("banner_small_1", "12-a");
            var second = await rig.Client.GetCollectionAsync("banner_small_1");
            Assert.Equal("12-a", (string)rig.Payload(1)["knownVersion"]);
            Assert.Equal(ContentSource.ServerUnchanged, second.Source);
            Assert.Equal(2, second.Items.Count);

            rig.Caller.Answers.Enqueue(new ApiException(new ApiError("COLLECTION_NOT_FOUND", 404, "gone")));
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetCollectionAsync("banner_small_1"));
            Assert.Null(rig.Client.Cache.GetCollection("banner_small_1"));
        }

        [Fact]
        public async Task CollectionItemSendsModeAndKnownContentsAndUsesTheCacheWhenUnchanged()
        {
            var rig = new Rig();
            var tea = rig.Content("ad_tea", 3);
            rig.FullCollection(rig.Collection("banner_small_1", "12-a", items: new[] { tea, rig.Content("ad_car") }));
            await rig.Client.GetCollectionAsync("banner_small_1");

            rig.SameItem("banner_small_1", "ad_tea", 3);
            var r = await rig.Client.GetCollectionItemAsync("banner_small_1", CollectionItemMode.Random);
            var body = rig.Payload(1);
            Assert.Equal("publication_collection_item", rig.Caller.Calls[1].Id);
            Assert.Equal("random", (string)body["mode"]);
            Assert.Equal(3, (int)body["known"]["ad_tea"]);
            Assert.Equal(1, (int)body["known"]["ad_car"]);
            Assert.Equal(ContentSource.ServerUnchanged, r.Source);
            Assert.Equal("ad_tea", r.ContentId);
            Assert.True(r.IsReady);

            rig.Item("banner_small_1", rig.Content("ad_new", 1), 4, 5, "index");
            var at = await rig.Client.GetCollectionItemAsync("banner_small_1", CollectionItemMode.At(4));
            Assert.Equal("index", (string)rig.Payload(2)["mode"]);
            Assert.Equal(4, (int)rig.Payload(2)["index"]);
            Assert.Equal("ad_new", at.ContentId);
            Assert.Equal(4, at.Index);
            Assert.Equal(5, at.Count);
            Assert.NotNull(rig.Client.Cache.GetContent("ad_new"));

            rig.Item("banner_small_1", rig.Content("ad_car"), 1, 2, "sequential");
            await rig.Client.GetCollectionItemAsync("banner_small_1");
            Assert.Null(rig.Payload(3)["mode"]);
            Assert.Null(rig.Payload(3)["index"]);

            rig.Item("banner_small_1", rig.Content("ad_car"), 0, 2, "first");
            await rig.Client.GetCollectionItemAsync("banner_small_1", CollectionItemMode.First);
            Assert.Equal("first", (string)rig.Payload(4)["mode"]);
            rig.Item("banner_small_1", rig.Content("ad_car"), 0, 2, "sequential");
            await rig.Client.GetCollectionItemAsync("banner_small_1", CollectionItemMode.Sequential);
            Assert.Equal("sequential", (string)rig.Payload(5)["mode"]);
        }

        [Fact]
        public async Task UnchangedItemThatIsNotCachedAsksAgainWithoutKnown()
        {
            var rig = new Rig();
            rig.SameItem("c1", "a", 1);
            rig.Item("c1", rig.Content("a"));
            var r = await rig.Client.GetCollectionItemAsync("c1");
            Assert.Equal("a", r.ContentId);
            Assert.Empty((JObject)rig.Payload(1)["known"]);
        }

        [Fact]
        public async Task EmptyCollectionGivesNoContent()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue("{\"collectionId\":\"c1\",\"collectionVersion\":\"1\",\"mode\":\"random\",\"index\":-1,\"count\":0,\"contentId\":null,\"unchanged\":false}");
            var r = await rig.Client.GetCollectionItemAsync("c1");
            Assert.False(r.HasContent);
            Assert.Equal(-1, r.Index);
        }

        [Fact]
        public async Task OfflineAllowedRotatesLocallyThroughItemsWhoseFilesAreOnDisk()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var b = rig.Content("b");
            var c = rig.Content("c");
            rig.FullCollection(rig.Collection("c1", "1", items: new[] { a, b, c }));
            await rig.Client.GetCollectionAsync("c1");
            rig.Item("c1", a);
            await rig.Client.GetCollectionItemAsync("c1");
            await rig.Client.EnsureFileAsync(c["file"].ToObject<ContentFile>());

            rig.NetworkDown();
            var first = await rig.Client.GetCollectionItemAsync("c1");
            Assert.Equal(ContentSource.OfflineCache, first.Source);
            Assert.Equal("c", first.ContentId);
            Assert.Equal(2, first.Index);
            Assert.True(first.IsReady);

            rig.NetworkDown();
            Assert.Equal("a", (await rig.Client.GetCollectionItemAsync("c1")).ContentId);

            rig.NetworkDown();
            Assert.Equal("a", (await rig.Client.GetCollectionItemAsync("c1", CollectionItemMode.First)).ContentId);

            rig.NetworkDown();
            Assert.False((await rig.Client.GetCollectionItemAsync("c1", CollectionItemMode.At(1))).HasContent);

            rig.NetworkDown();
            var offlineCollection = await rig.Client.GetCollectionAsync("c1");
            Assert.Equal(ContentSource.OfflineCache, offlineCollection.Source);
        }

        [Fact]
        public async Task OfflineRandomNeverRepeatsTheLastPick()
        {
            var rig = new Rig();
            var items = new[] { rig.Content("a"), rig.Content("b"), rig.Content("c") };
            rig.FullCollection(rig.Collection("c1", "1", rotation: "random", items: items));
            await rig.Client.GetCollectionAsync("c1");
            foreach (var i in items)
            {
                await rig.Client.EnsureFileAsync(i["file"].ToObject<ContentFile>());
            }

            string last = null;
            for (var n = 0; n < 8; n++)
            {
                rig.NetworkDown();
                var r = await rig.Client.GetCollectionItemAsync("c1");
                Assert.Equal(ContentSource.OfflineCache, r.Source);
                Assert.NotEqual(last, r.ContentId);
                last = r.ContentId;
            }
        }

        [Fact]
        public async Task OfflineWithoutTheCollectionFallsBackToTheLastPickWhenTheIndexAllowsIt()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "40", ["unchanged"] = false, ["collections"] = new JArray(new JObject { ["collectionId"] = "c1", ["version"] = "1", ["count"] = 1, ["offlinePolicy"] = "offline_allowed", ["cacheSeconds"] = 60 }) }.ToString());
            await rig.Client.GetAllCollectionsAsync();
            rig.Item("c1", rig.Content("a"));
            await rig.Client.GetCollectionItemAsync("c1");
            rig.NetworkDown();
            var r = await rig.Client.GetCollectionItemAsync("c1");
            Assert.Equal(ContentSource.OfflineCache, r.Source);
            Assert.Equal("a", r.ContentId);
            Assert.True(r.IsReady);
        }

        [Fact]
        public async Task ForceOnlineFailsClearlyWhenTheServerIsUnreachable()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            rig.FullCollection(rig.Collection("c1", "1", policy: "force_online", items: a));
            await rig.Client.GetCollectionAsync("c1");
            rig.Item("c1", a);
            Assert.True((await rig.Client.GetCollectionItemAsync("c1")).IsReady);

            rig.NetworkDown();
            var e = await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetCollectionItemAsync("c1"));
            Assert.Equal(ContentErrorCodes.Offline, e.Error.Code);
            rig.NetworkDown();
            var e2 = await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetCollectionAsync("c1"));
            Assert.Equal(ContentErrorCodes.Offline, e2.Error.Code);
        }

        [Fact]
        public async Task NoCacheAndNoNetworkRethrowsTheNetworkError()
        {
            var rig = new Rig();
            rig.NetworkDown();
            var e = await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetCollectionItemAsync("c1"));
            Assert.Equal(ApiError.NetworkErrorCode, e.Error.Code);
        }

        [Fact]
        public async Task FreshOfflineAllowedCollectionSkipsTheServerOnlyWhenAskedTo()
        {
            var rig = new Rig(new MediaOptions { SkipServerWhileFresh = true });
            rig.FullCollection(rig.Collection("c1", "1", cacheSeconds: 60, items: new[] { rig.Content("a"), rig.Content("b") }));
            await rig.Client.GetCollectionAsync("c1");
            rig.Clock.Advance(30);
            var cached = await rig.Client.GetCollectionItemAsync("c1");
            Assert.Equal(ContentSource.Cache, cached.Source);
            Assert.Equal("a", cached.ContentId);
            Assert.True(cached.IsReady);
            Assert.Equal(ContentSource.Cache, (await rig.Client.GetCollectionAsync("c1")).Source);
            Assert.Single(rig.Caller.Calls);
            rig.Clock.Advance(31);
            rig.SameCollection("c1", "1");
            Assert.Equal(ContentSource.ServerUnchanged, (await rig.Client.GetCollectionAsync("c1")).Source);
            Assert.Equal(2, rig.Caller.Calls.Count);
        }

        [Fact]
        public async Task ForceOnlineIsNeverServedFromAFreshCache()
        {
            var rig = new Rig(new MediaOptions { SkipServerWhileFresh = true });
            var a = rig.Content("a");
            rig.FullCollection(rig.Collection("c1", "1", policy: "force_online", cacheSeconds: 600, items: a));
            await rig.Client.GetCollectionAsync("c1");
            rig.Item("c1", a);
            var r = await rig.Client.GetCollectionItemAsync("c1");
            Assert.Equal(ContentSource.Server, r.Source);
            Assert.Equal(2, rig.Caller.Calls.Count);
        }

        [Fact]
        public async Task LocalPickFromTheWholeCollection()
        {
            var rig = new Rig();
            rig.FullCollection(rig.Collection("c1", "1", items: new[] { rig.Content("a"), rig.Content("b"), rig.Content("c") }));
            var r = await rig.Client.PickFromCollectionAsync("c1", CollectionItemMode.Random);
            Assert.Contains(r.ContentId, new[] { "a", "b", "c" });
            Assert.True(r.IsReady);
            Assert.Single(rig.Caller.Calls);
            rig.SameCollection("c1", "1");
            var next = await rig.Client.PickFromCollectionAsync("c1", CollectionItemMode.Random);
            Assert.NotEqual(r.ContentId, next.ContentId);
        }

        [Fact]
        public async Task AllCollectionsUseTheGlobalVersionAndForgetRemovedCollections()
        {
            var rig = new Rig();
            JObject Info(string id) => new JObject { ["collectionId"] = id, ["name"] = id, ["version"] = "1", ["count"] = 2, ["mediaClass"] = "image", ["rotation"] = "random", ["offlinePolicy"] = "offline_allowed", ["cacheSeconds"] = 3600 };
            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "40-z", ["unchanged"] = false, ["collections"] = new JArray(Info("c1"), Info("c2")) }.ToString());
            var full = await rig.Client.GetAllCollectionsAsync();
            Assert.Equal("publication_collections", rig.Caller.Calls[0].Id);
            Assert.Equal(2, full.Collections.Count);
            Assert.Equal("random", full.Find("c2").Rotation);

            rig.Caller.Answers.Enqueue("{\"version\":\"40-z\",\"unchanged\":true}");
            var same = await rig.Client.GetAllCollectionsAsync();
            Assert.Equal("40-z", (string)rig.Payload(1)["knownVersion"]);
            Assert.Equal(ContentSource.ServerUnchanged, same.Source);
            Assert.Equal(2, same.Collections.Count);

            rig.FullCollection(rig.Collection("c2", "1", items: rig.Content("a")));
            await rig.Client.GetCollectionAsync("c2");
            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "41-z", ["unchanged"] = false, ["collections"] = new JArray(Info("c1")) }.ToString());
            await rig.Client.GetAllCollectionsAsync();
            Assert.Null(rig.Client.Cache.GetCollection("c2"));

            rig.NetworkDown();
            var offline = await rig.Client.GetAllCollectionsAsync();
            Assert.Equal(ContentSource.OfflineCache, offline.Source);
            Assert.Single(offline.Collections);
        }

        [Fact]
        public void FileChoiceFollowsSizeThenDefaultThenLargeMediumSmall()
        {
            ContentFile F(string s) => new ContentFile { Size = s, Url = "/" + s };
            var all = new Dictionary<string, ContentFile> { ["small"] = F("small"), ["medium"] = F("medium"), ["large"] = F("large"), ["default"] = F("default") };
            Assert.Equal("medium", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("medium");
            Assert.Equal("default", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("default");
            Assert.Equal("large", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("large");
            Assert.Equal("small", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("small");
            Assert.Null(MediaRules.ChooseFile(all, "medium"));
            var content = new MediaContent { File = F("server"), Files = new Dictionary<string, ContentFile> { ["small"] = F("small") } };
            Assert.Equal("server", content.FileFor(null).Size);
            Assert.Equal("server", content.FileFor("").Size);
            Assert.Equal("small", content.FileFor("small").Size);
            Assert.Equal("small", content.FileFor("large").Size);
        }

        [Fact]
        public void RelativeUrlsResolveAgainstTheServer()
        {
            Assert.Equal("https://h:443/v2/content/media/x.png", MediaRules.ResolveUrl("https://h:443", "/v2/content/media/x.png"));
            Assert.Equal("https://h:443/v2/x.png", MediaRules.ResolveUrl("https://h:443/", "v2/x.png"));
            Assert.Equal("https://h/v2/x.png", MediaRules.ResolveUrl("https://h/api/", "/v2/x.png"));
            Assert.Equal("https://cdn/x.png", MediaRules.ResolveUrl("https://h:443", "https://cdn/x.png"));
            Assert.Equal("http://cdn/x.png", MediaRules.ResolveUrl("http://h:7350", "//cdn/x.png"));
            Assert.Equal("/x.png", MediaRules.ResolveUrl(null, "/x.png"));
        }

        [Fact]
        public void FileNamesComeFromShaAndMime()
        {
            var sha = new string('A', 64);
            Assert.Equal(new string('a', 64) + ".png", MediaRules.FileName(new ContentFile { Sha256 = sha, Mime = "image/png", Url = "/x" }));
            Assert.Equal(new string('a', 64) + ".mp4", MediaRules.FileName(new ContentFile { Sha256 = sha, Url = "/v/" + sha + ".mp4" }));
            Assert.Equal(new string('a', 64) + ".ogg", MediaRules.FileName(new ContentFile { Sha256 = sha, Mime = "audio/ogg" }));
            Assert.StartsWith("u", MediaRules.FileName(new ContentFile { Url = "/no-sha.png" }));
            Assert.EndsWith(".png", MediaRules.FileName(new ContentFile { Url = "/no-sha.png" }));
            Assert.Null(MediaRules.FileName(new ContentFile()));
        }

        [Fact]
        public void PlatformNamesMatchTheServer()
        {
            Assert.Equal("android", MediaRules.PlatformName("Android"));
            Assert.Equal("ios", MediaRules.PlatformName("IPhonePlayer"));
            Assert.Equal("web", MediaRules.PlatformName("WebGLPlayer"));
            Assert.Equal("windows", MediaRules.PlatformName("WindowsEditor"));
            Assert.Equal("macos", MediaRules.PlatformName("OSXPlayer"));
            Assert.Equal("linux", MediaRules.PlatformName("LinuxPlayer"));
        }

        [Fact]
        public async Task AFieldOfTheWrongShapeIsSkippedNotFatal()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            a["files"] = new JArray();
            rig.Item("c1", a);
            var r = await rig.Client.GetCollectionItemAsync("c1");
            Assert.True(r.IsReady);
        }

        [Fact]
        public async Task ViewsAreSentInChunksAndQueuedWhileOffline()
        {
            var rig = new Rig();
            rig.NetworkDown();
            var queued = await rig.Client.ReportViewAsync("c1", "a");
            Assert.Equal(1, queued.Queued);

            rig.Caller.Responder = (id, payload) =>
            {
                var items = (JArray)JObject.Parse(payload)["items"];
                return new JObject { ["counted"] = new JArray(items.Select(i => new JObject { ["collectionId"] = i["collectionId"], ["contentId"] = i["contentId"], ["unique"] = false })), ["skipped"] = new JArray(), ["day"] = "2026-12-07" }.ToString();
            };
            var many = Enumerable.Range(0, 24).Select(i => new ContentViewItem("c1", "x" + i)).ToList();
            var report = await rig.Client.ReportViewsAsync(many);
            Assert.Equal("publication_content_view", rig.Caller.Calls[1].Id);
            Assert.Equal(25, report.Counted.Count);
            Assert.Equal("a", report.Counted[0].ContentId);
            Assert.Equal(3, rig.Caller.Calls.Count);
            Assert.Equal(20, ((JArray)rig.Payload(1)["items"]).Count);
            Assert.Equal("c1", (string)rig.Payload(1)["items"][0]["collectionId"]);
            Assert.Empty(rig.Client.Cache.GetPendingViews());
        }

        [Fact]
        public async Task ClickSendsCollectionAndContentAndReadsTheAction()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue("{\"counted\":true,\"contentId\":\"a\",\"action\":{\"type\":\"screen\",\"value\":\"shop\",\"label\":\"Shop\"}}");
            var r = await rig.Client.ReportClickAsync("c1", "a");
            Assert.True(r.Counted);
            Assert.Equal("a", r.ContentId);
            Assert.Equal(ContentActionType.Screen, r.Action.Type);
            Assert.Equal("shop", r.Action.Value);
            Assert.Equal("publication_content_click", rig.Caller.Calls[0].Id);
            Assert.Equal("c1", (string)rig.Payload(0)["collectionId"]);
            Assert.Equal("a", (string)rig.Payload(0)["contentId"]);
        }

        [Fact]
        public async Task PruneDropsUnreferencedFilesAndKeepsTheShownOneUnderACap()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var b = rig.Content("b");
            rig.FullCollection(rig.Collection("c1", "1", items: new[] { a, b }));
            await rig.Client.GetCollectionAsync("c1");
            rig.Item("c1", a);
            await rig.Client.GetCollectionItemAsync("c1");
            await rig.Client.EnsureFileAsync(b["file"].ToObject<ContentFile>());
            rig.Storage.Put("orphan.png", new byte[100]);
            var pruned = rig.Client.PruneCache();
            Assert.Equal(1, pruned.DeletedFiles);
            Assert.Equal(100, pruned.FreedBytes);
            Assert.Equal(2, rig.Storage.Files().Count());

            var capped = rig.Client.PruneCache(1);
            Assert.Equal(1, capped.DeletedFiles);
            Assert.True(rig.Client.HasFile(a["file"].ToObject<ContentFile>()));
            Assert.False(rig.Client.HasFile(b["file"].ToObject<ContentFile>()));
        }

        [Fact]
        public async Task FileStorageWritesShaNamedFilesUnderTheRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "nf-media-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var downloader = new FakeDownloader();
                var data = Bytes("png-bytes");
                var sha = MediaRules.Sha256Hex(data);
                downloader.Files[Base + "/v2/content/media/" + sha + ".png"] = data;
                var client = new MediaClient(new FakeCaller(), new MediaOptions { Root = root }, null, downloader, new FakeClock(), null, Base);
                var path = await client.EnsureFileAsync(new ContentFile { Url = "/v2/content/media/" + sha + ".png", Sha256 = sha, Bytes = data.Length, Mime = "image/png" });
                Assert.Equal(Path.Combine(root, sha + ".png"), path);
                Assert.Equal(data, File.ReadAllBytes(path));
                Assert.Empty(Directory.GetFiles(root, "*.part"));
                client.Cache.PutIndex(new CachedCollectionIndex { Version = "v" });
                Assert.Equal("v", client.Cache.GetIndex().Version);
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }
    }
}
