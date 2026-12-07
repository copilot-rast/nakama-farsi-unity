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

        public bool Offline { get; set; }

        public async Task DownloadAsync(string url, Stream target, int timeoutSeconds, CancellationToken ct)
        {
            Urls.Add(url);
            if (Offline || !Files.TryGetValue(url, out var data))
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

        private static string Sha(byte[] data) => MediaRules.Sha256Hex(data);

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

            public JObject File(string name, string size = "large", bool relative = true, string mime = "image/png")
            {
                var data = Bytes("file-" + name + "-" + size);
                var sha = Sha(data);
                var ext = mime == "video/mp4" ? ".mp4" : ".png";
                var url = (relative ? "/v2/content/media/" : "https://cdn.example.com/media/") + sha + ext;
                Downloader.Files[relative ? Base + url : url] = data;
                return new JObject { ["size"] = size, ["url"] = url, ["sha256"] = sha, ["bytes"] = data.Length, ["mime"] = mime, ["width"] = 64, ["height"] = 32, ["exactSize"] = true };
            }

            public JObject Content(string name, string kind = "image")
            {
                var file = File(name);
                return new JObject
                {
                    ["id"] = Guid.NewGuid().ToString(),
                    ["name"] = name,
                    ["title"] = name,
                    ["mediaClass"] = kind,
                    ["version"] = 1,
                    ["file"] = file,
                    ["files"] = new JObject { ["large"] = file },
                    ["action"] = new JObject { ["type"] = "url", ["url"] = "https://example.com/" + name },
                };
            }

            public JObject Position(string id, string version, string selected, string policy = "offline_allowed", string rotation = "sequential", int cacheSeconds = 3600, params JObject[] contents) =>
                new JObject
                {
                    ["positionId"] = id,
                    ["name"] = id,
                    ["version"] = version,
                    ["sizeClass"] = "large",
                    ["mediaClass"] = "image",
                    ["rotation"] = rotation,
                    ["offlinePolicy"] = policy,
                    ["cacheSeconds"] = cacheSeconds,
                    ["contents"] = new JArray(contents.Cast<object>().ToArray()),
                    ["selected"] = selected,
                };

            public void Full(JObject position, string selected) =>
                Caller.Answers.Enqueue(new JObject { ["positionId"] = position["positionId"], ["version"] = position["version"], ["unchanged"] = false, ["position"] = position, ["selected"] = selected }.ToString());

            public void Unchanged(string id, string version, string selected, string policy = "offline_allowed", int cacheSeconds = 3600) =>
                Caller.Answers.Enqueue(new JObject { ["positionId"] = id, ["version"] = version, ["unchanged"] = true, ["selected"] = selected, ["offlinePolicy"] = policy, ["cacheSeconds"] = cacheSeconds }.ToString());

            public void NetworkDown() => Caller.Answers.Enqueue(new ApiException(ApiError.Network("offline")));
        }

        [Fact]
        public async Task FirstCallDownloadsBySha256AndTheNextCallReusesTheFile()
        {
            var rig = new Rig();
            var a = rig.Content("ad_tea");
            var pos = rig.Position("highway_banner_1", "12-a", "ad_tea", contents: a);
            rig.Full(pos, "ad_tea");
            var first = await rig.Client.GetByPositionIdAsync("highway_banner_1");
            Assert.Equal(MediaSource.Server, first.Source);
            Assert.Equal("ad_tea", first.Content.Name);
            Assert.True(first.IsReady);
            Assert.Equal("memory/" + (string)a["file"]["sha256"] + ".png", first.LocalPath);
            Assert.Single(rig.Downloader.Urls);
            Assert.Equal(Base + (string)a["file"]["url"], rig.Downloader.Urls[0]);

            var request = JObject.Parse(rig.Caller.Calls[0].Payload);
            Assert.Equal("publication_media_position", rig.Caller.Calls[0].Id);
            Assert.Equal(string.Empty, (string)request["knownVersion"]);
            Assert.True((bool)request["advance"]);
            Assert.Equal("android", (string)request["platform"]);
            Assert.Equal("1.4.0", (string)request["version"]);

            rig.Unchanged("highway_banner_1", "12-a", "ad_tea");
            var second = await rig.Client.GetByPositionIdAsync("highway_banner_1");
            Assert.Equal(MediaSource.ServerUnchanged, second.Source);
            Assert.True(second.IsReady);
            Assert.Single(rig.Downloader.Urls);
            Assert.Equal("12-a", (string)JObject.Parse(rig.Caller.Calls[1].Payload)["knownVersion"]);
        }

        [Fact]
        public async Task UnchangedAnswerReturnsTheCachedPositionWithTheNewPick()
        {
            var rig = new Rig();
            var pos = rig.Position("p1", "3-x", "a", contents: new[] { rig.Content("a"), rig.Content("b") });
            rig.Full(pos, "a");
            await rig.Client.GetByPositionIdAsync("p1");
            rig.Unchanged("p1", "3-x", "b", "offline_allowed", 120);
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal("b", r.Selected);
            Assert.Equal("b", r.Content.Name);
            Assert.Equal(2, r.Position.Contents.Count);
            Assert.Equal(120, r.Position.CacheSeconds);
            Assert.Equal("b", rig.Client.Cache.GetPosition("p1").LastShown);
        }

        [Fact]
        public async Task UnchangedAnswerWithoutCacheAsksAgainForTheFullPosition()
        {
            var rig = new Rig();
            rig.Unchanged("p1", "3-x", "a");
            rig.Full(rig.Position("p1", "3-x", "a", contents: rig.Content("a")), "a");
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal("a", r.Content.Name);
            Assert.Equal(2, rig.Caller.Calls.Count);
            Assert.Equal(string.Empty, (string)JObject.Parse(rig.Caller.Calls[1].Payload)["knownVersion"]);
        }

        [Fact]
        public async Task ShaMismatchDeletesTheDownloadAndReportsCorruptFile()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            rig.Downloader.Files[Base + (string)a["file"]["url"]] = Bytes("file-a-larg!");
            rig.Full(rig.Position("p1", "1", "a", contents: a), "a");
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.False(r.IsReady);
            Assert.Equal(MediaErrorCodes.FileCorrupt, r.FileError.Code);
            Assert.Empty(rig.Storage.Files());
        }

        [Fact]
        public async Task FileWithWrongSizeOnDiskIsDownloadedAgain()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var name = (string)a["file"]["sha256"] + ".png";
            rig.Storage.Put(name, Bytes("short"));
            rig.Full(rig.Position("p1", "1", "a", contents: a), "a");
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.True(r.IsReady);
            Assert.Single(rig.Downloader.Urls);
            Assert.Equal((long)a["file"]["bytes"], rig.Storage.Length(name));
        }

        [Fact]
        public async Task ParallelRequestsForOneFileDownloadItOnce()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var file = a["file"].ToObject<MediaFile>();
            var paths = await Task.WhenAll(rig.Client.EnsureFileAsync(file), rig.Client.EnsureFileAsync(file), rig.Client.EnsureFileAsync(file));
            Assert.All(paths, p => Assert.Equal(paths[0], p));
            Assert.Single(rig.Downloader.Urls);
        }

        [Fact]
        public async Task OfflineAllowedFallsBackToTheCacheAndRotatesThroughDownloadedContents()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var b = rig.Content("b");
            var c = rig.Content("c");
            rig.Full(rig.Position("p1", "1", "a", contents: new[] { a, b, c }), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            await rig.Client.EnsureFileAsync(c["file"].ToObject<MediaFile>());

            rig.NetworkDown();
            var first = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal(MediaSource.OfflineCache, first.Source);
            Assert.Equal("c", first.Selected);
            Assert.True(first.IsReady);

            rig.NetworkDown();
            var second = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal("a", second.Selected);

            rig.NetworkDown();
            var same = await rig.Client.GetByPositionIdAsync("p1", advance: false);
            Assert.Equal("a", same.Selected);
        }

        [Fact]
        public async Task OfflineRandomRotationNeverRepeatsTheLastPick()
        {
            var rig = new Rig();
            rig.Full(rig.Position("p1", "1", "a", rotation: "random", contents: new[] { rig.Content("a"), rig.Content("b"), rig.Content("c") }), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            foreach (var n in new[] { "b", "c" })
            {
                var c = rig.Client.Cache.GetPosition("p1").Position.Find(n);
                await rig.Client.EnsureFileAsync(c.File);
            }

            var last = "a";
            for (var i = 0; i < 8; i++)
            {
                rig.NetworkDown();
                var r = await rig.Client.GetByPositionIdAsync("p1");
                Assert.Equal(MediaSource.OfflineCache, r.Source);
                Assert.NotEqual(last, r.Selected);
                last = r.Selected;
            }
        }

        [Fact]
        public async Task OfflineWithNothingOnDiskGivesAnEmptyPick()
        {
            var rig = new Rig(new MediaOptions { DownloadSelected = false });
            rig.Full(rig.Position("p1", "1", "a", contents: rig.Content("a")), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            rig.NetworkDown();
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal(MediaSource.OfflineCache, r.Source);
            Assert.False(r.HasContent);
        }

        [Fact]
        public async Task ForceOnlineFailsClearlyWhenTheServerIsUnreachable()
        {
            var rig = new Rig();
            rig.Full(rig.Position("p1", "1", "a", policy: "force_online", contents: rig.Content("a")), "a");
            var ok = await rig.Client.GetByPositionIdAsync("p1");
            Assert.True(ok.IsReady);
            rig.NetworkDown();
            var e = await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetByPositionIdAsync("p1"));
            Assert.Equal(MediaErrorCodes.Offline, e.Error.Code);
        }

        [Fact]
        public async Task NoCacheAndNoNetworkRethrowsTheNetworkError()
        {
            var rig = new Rig();
            rig.NetworkDown();
            var e = await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetByPositionIdAsync("p1"));
            Assert.Equal(ApiError.NetworkErrorCode, e.Error.Code);
        }

        [Fact]
        public async Task FreshOfflineAllowedPositionSkipsTheServerOnlyWhenAskedTo()
        {
            var rig = new Rig(new MediaOptions { SkipServerWhileFresh = true });
            rig.Full(rig.Position("p1", "1", "a", cacheSeconds: 60, contents: new[] { rig.Content("a"), rig.Content("b") }), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            rig.Clock.Advance(30);
            var cached = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal(MediaSource.Cache, cached.Source);
            Assert.Equal("b", cached.Selected);
            Assert.True(cached.IsReady);
            Assert.Single(rig.Caller.Calls);
            rig.Clock.Advance(31);
            rig.Unchanged("p1", "1", "a", "offline_allowed", 60);
            var again = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal(MediaSource.ServerUnchanged, again.Source);
            Assert.Equal(2, rig.Caller.Calls.Count);
        }

        [Fact]
        public async Task ForceOnlineIsNeverServedFromAFreshCache()
        {
            var rig = new Rig(new MediaOptions { SkipServerWhileFresh = true });
            rig.Full(rig.Position("p1", "1", "a", policy: "force_online", cacheSeconds: 600, contents: rig.Content("a")), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            rig.Unchanged("p1", "1", "a", "force_online", 600);
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal(MediaSource.ServerUnchanged, r.Source);
            Assert.Equal(2, rig.Caller.Calls.Count);
        }

        [Fact]
        public async Task AFieldOfTheWrongShapeIsSkippedNotFatal()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            a["files"] = new JArray();
            rig.Full(rig.Position("p1", "1", "a", contents: a), "a");
            var r = await rig.Client.GetByPositionIdAsync("p1");
            Assert.True(r.IsReady);
        }

        [Fact]
        public async Task MissingPositionIsForgotten()
        {
            var rig = new Rig();
            rig.Full(rig.Position("p1", "1", "a", contents: rig.Content("a")), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            rig.Caller.Answers.Enqueue(new ApiException(new ApiError("BANNER_LIST_NOT_FOUND", 404, "gone")));
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetByPositionIdAsync("p1"));
            Assert.Null(rig.Client.Cache.GetPosition("p1"));
        }

        [Fact]
        public void FileChoiceFollowsSizeThenDefaultThenLargeMediumSmall()
        {
            MediaFile F(string s) => new MediaFile { Size = s, Url = "/" + s };
            var all = new Dictionary<string, MediaFile> { ["small"] = F("small"), ["medium"] = F("medium"), ["large"] = F("large"), ["default"] = F("default") };
            Assert.Equal("medium", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("medium");
            Assert.Equal("default", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("default");
            Assert.Equal("large", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("large");
            Assert.Equal("small", MediaRules.ChooseFile(all, "medium").Size);
            all.Remove("small");
            Assert.Null(MediaRules.ChooseFile(all, "medium"));
            var content = new MediaContent { File = F("server"), Files = new Dictionary<string, MediaFile> { ["small"] = F("small") } };
            Assert.Equal("server", MediaRules.FileFor(content, null).Size);
            Assert.Equal("small", MediaRules.FileFor(content, "small").Size);
            Assert.Equal("small", MediaRules.FileFor(content, "large").Size);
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
            Assert.Equal(new string('a', 64) + ".png", MediaRules.FileName(new MediaFile { Sha256 = sha, Mime = "image/png", Url = "/x" }));
            Assert.Equal(new string('a', 64) + ".mp4", MediaRules.FileName(new MediaFile { Sha256 = sha, Url = "/v/" + sha + ".mp4" }));
            Assert.Equal(new string('a', 64) + ".ogg", MediaRules.FileName(new MediaFile { Sha256 = sha, Mime = "audio/ogg" }));
            Assert.StartsWith("u", MediaRules.FileName(new MediaFile { Url = "/no-sha.png" }));
            Assert.EndsWith(".png", MediaRules.FileName(new MediaFile { Url = "/no-sha.png" }));
            Assert.Null(MediaRules.FileName(new MediaFile()));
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
        public async Task AllPositionsUseTheGlobalVersionAndServeUnchangedFromCache()
        {
            var rig = new Rig();
            var p1 = rig.Position("p1", "1", "a", contents: new[] { rig.Content("a"), rig.Content("b") });
            var p2 = rig.Position("p2", "4", null, policy: "force_online", contents: new JObject[0]);
            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "40-z", ["unchanged"] = false, ["positions"] = new JArray(p1, p2), ["selected"] = new JObject { ["p1"] = "a", ["p2"] = null } }.ToString());
            var full = await rig.Client.GetAllPositionsAsync();
            Assert.Equal(MediaSource.Server, full.Source);
            Assert.Equal(2, full.Positions.Count);
            Assert.Equal("a", full.Selected["p1"]);
            Assert.Null(full.Selected["p2"]);

            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "40-z", ["unchanged"] = true, ["selected"] = new JObject { ["p1"] = "b", ["p2"] = null } }.ToString());
            var same = await rig.Client.GetAllPositionsAsync();
            Assert.Equal("40-z", (string)JObject.Parse(rig.Caller.Calls[1].Payload)["knownVersion"]);
            Assert.Equal(MediaSource.ServerUnchanged, same.Source);
            Assert.Equal("b", same.Find("p1").Selected);
            Assert.Equal("1", (string)JObject.Parse(rig.Client.Storage.ReadText(MediaCache.PositionKey("p1")))["position"]["version"]);

            rig.Unchanged("p1", "1", "a");
            var one = await rig.Client.GetByPositionIdAsync("p1");
            Assert.Equal("1", (string)JObject.Parse(rig.Caller.Calls[2].Payload)["knownVersion"]);
            Assert.Equal("a", one.Selected);

            rig.Caller.Answers.Enqueue(new JObject { ["version"] = "41-z", ["unchanged"] = false, ["positions"] = new JArray(p1), ["selected"] = new JObject { ["p1"] = "a" } }.ToString());
            await rig.Client.GetAllPositionsAsync();
            Assert.Null(rig.Client.Cache.GetPosition("p2"));

            rig.NetworkDown();
            var offline = await rig.Client.GetAllPositionsAsync();
            Assert.Equal(MediaSource.OfflineCache, offline.Source);
            Assert.Single(offline.Positions);
        }

        [Fact]
        public async Task ContentByNameUsesItsVersionAndForgetsUnavailableContent()
        {
            var rig = new Rig();
            var c = rig.Content("cinematic_ch1", "video");
            c["file"]["mime"] = "video/mp4";
            c["video"] = new JObject { ["loop"] = false, ["muted"] = false, ["volume"] = 0.5, ["aspect"] = "fill", ["playbackSpeed"] = 1.25 };
            rig.Caller.Answers.Enqueue(new JObject { ["name"] = "cinematic_ch1", ["version"] = 3, ["unchanged"] = false, ["content"] = c }.ToString());
            var first = await rig.Client.GetContentByNameAsync("cinematic_ch1");
            Assert.False(first.Content.Video.Loop);
            Assert.Equal(0.5f, first.Content.Video.Volume);
            Assert.Equal(1.25f, first.Content.Video.PlaybackSpeed);
            Assert.EndsWith(".mp4", first.LocalPath);
            Assert.StartsWith(Base, first.FileUrl);
            Assert.Null(JObject.Parse(rig.Caller.Calls[0].Payload)["knownVersion"]);

            rig.Caller.Answers.Enqueue(new JObject { ["name"] = "cinematic_ch1", ["version"] = 1, ["unchanged"] = true }.ToString());
            var second = await rig.Client.GetContentByNameAsync("cinematic_ch1");
            Assert.Equal(MediaSource.ServerUnchanged, second.Source);
            Assert.Equal(1, (int)JObject.Parse(rig.Caller.Calls[1].Payload)["knownVersion"]);

            rig.NetworkDown();
            var offline = await rig.Client.GetContentByNameAsync("cinematic_ch1");
            Assert.Equal(MediaSource.OfflineCache, offline.Source);
            Assert.True(offline.IsReady);

            rig.Caller.Answers.Enqueue(new ApiException(new ApiError("MEDIA_CONTENT_NOT_AVAILABLE", 404, "not live")));
            await Assert.ThrowsAsync<ApiException>(() => rig.Client.GetContentByNameAsync("cinematic_ch1"));
            Assert.Null(rig.Client.Cache.GetContent("cinematic_ch1"));
        }

        [Fact]
        public async Task ViewsAreSentInChunksAndQueuedWhileOffline()
        {
            var rig = new Rig();
            rig.NetworkDown();
            var queued = await rig.Client.ReportViewAsync("p1", "a");
            Assert.Equal(1, queued.Queued);

            rig.Caller.Responder = (id, payload) =>
            {
                var items = (JArray)JObject.Parse(payload)["items"];
                return new JObject { ["counted"] = new JArray(items.Select(i => new JObject { ["positionId"] = i["positionId"], ["content"] = i["content"], ["unique"] = false })), ["skipped"] = new JArray(), ["day"] = "2026-12-07" }.ToString();
            };
            var many = Enumerable.Range(0, 24).Select(i => new MediaViewItem("p1", "c" + i)).ToList();
            var report = await rig.Client.ReportViewsAsync(many);
            Assert.Equal(25, report.Counted.Count);
            Assert.Equal("a", report.Counted[0].Content);
            Assert.Equal(3, rig.Caller.Calls.Count);
            Assert.Equal(20, ((JArray)JObject.Parse(rig.Caller.Calls[1].Payload)["items"]).Count);
            Assert.Equal(0, report.Queued);
            Assert.Empty(rig.Client.Cache.GetPendingViews());
        }

        [Fact]
        public async Task ClickSendsPositionAndContentAndReadsTheAction()
        {
            var rig = new Rig();
            rig.Caller.Answers.Enqueue("{\"counted\":true,\"content\":\"a\",\"action\":{\"type\":\"screen\",\"value\":\"shop\"}}");
            var r = await rig.Client.ReportClickAsync("p1", "a");
            Assert.True(r.Counted);
            Assert.Equal("screen", r.Action.Type);
            Assert.Equal("shop", r.Action.Value);
            var body = JObject.Parse(rig.Caller.Calls[0].Payload);
            Assert.Equal("publication_media_click", rig.Caller.Calls[0].Id);
            Assert.Equal("p1", (string)body["positionId"]);
            Assert.Equal("a", (string)body["content"]);
        }

        [Fact]
        public async Task PruneDropsUnreferencedFilesAndKeepsTheShownOneUnderACap()
        {
            var rig = new Rig();
            var a = rig.Content("a");
            var b = rig.Content("b");
            rig.Full(rig.Position("p1", "1", "a", contents: new[] { a, b }), "a");
            await rig.Client.GetByPositionIdAsync("p1");
            await rig.Client.EnsureFileAsync(b["file"].ToObject<MediaFile>());
            rig.Storage.Put("orphan.png", new byte[100]);
            var pruned = rig.Client.PruneCache();
            Assert.Equal(1, pruned.DeletedFiles);
            Assert.Equal(100, pruned.FreedBytes);
            Assert.Equal(2, rig.Storage.Files().Count());

            var capped = rig.Client.PruneCache(1);
            Assert.Equal(1, capped.DeletedFiles);
            Assert.True(rig.Client.HasFile(a["file"].ToObject<MediaFile>()));
            Assert.False(rig.Client.HasFile(b["file"].ToObject<MediaFile>()));
        }

        [Fact]
        public async Task FileStorageWritesShaNamedFilesUnderTheRoot()
        {
            var root = Path.Combine(Path.GetTempPath(), "nf-media-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                var caller = new FakeCaller();
                var downloader = new FakeDownloader();
                var data = Bytes("png-bytes");
                var sha = Sha(data);
                downloader.Files[Base + "/v2/content/media/" + sha + ".png"] = data;
                var client = new MediaClient(caller, new MediaOptions { Root = root }, null, downloader, new FakeClock(), null, Base);
                var path = await client.EnsureFileAsync(new MediaFile { Url = "/v2/content/media/" + sha + ".png", Sha256 = sha, Bytes = data.Length, Mime = "image/png" });
                Assert.Equal(Path.Combine(root, sha + ".png"), path);
                Assert.Equal(data, File.ReadAllBytes(path));
                Assert.Empty(Directory.GetFiles(root, "*.part"));
                client.Cache.PutIndex(new CachedMediaIndex { Version = "v" });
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
