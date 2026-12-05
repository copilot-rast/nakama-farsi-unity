using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Editor;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class CarSyncTests
    {
        private const string PullJson = @"{
  ""items"": [
    { ""assetId"": ""Hilux"", ""sourceGuid"": ""aa"", ""type"": ""GameData.VehicleCard"", ""folder"": ""Assets/Cards"", ""name"": ""VehicleCard_Hilux"", ""version"": 7, ""hash"": ""h7"",
      ""data"": { ""Id"": ""Hilux"", ""coin"": 900, ""unlockGem"": 70, ""Persianname"": ""هایلوکس"" }, ""hold"": [""unlockGem""], ""fields"": [""coin"", ""unlockGem"", ""Persianname"", ""Description""], ""create"": false, ""origin"": ""unity"", ""waitingUnity"": false },
    { ""assetId"": ""0123456789abcdef0123456789abcdef"", ""sourceGuid"": """", ""type"": ""VehiclePerformance"", ""folder"": ""Assets/Perf"", ""name"": ""Perf_New"", ""version"": 1, ""hash"": ""p1"",
      ""data"": { ""maxSpeedKmh"": 190 }, ""hold"": [], ""fields"": [""maxSpeedKmh""], ""create"": true, ""origin"": ""console"", ""waitingUnity"": true }
  ],
  ""deletes"": [ { ""assetId"": ""old"", ""sourceGuid"": ""bb"", ""type"": ""AssetData.Cards.AssetCard"", ""folder"": ""Assets/Parts"", ""name"": ""Old"" } ],
  ""conflicts"": [ { ""id"": 4, ""assetId"": ""Hilux"", ""carId"": ""Hilux"", ""type"": ""GameData.VehicleCard"", ""name"": ""VehicleCard_Hilux"", ""field"": ""unlockGem"", ""base"": 50, ""console"": 70, ""unity"": 60, ""status"": ""open"" } ],
  ""owners"": { ""VehicleCard.Persianname"": ""unity"", ""VehicleServiceCard.fuel"": ""console"" },
  ""defaultOwner"": ""both"",
  ""unity"": { ""Hilux"": ""h6"", ""Same"": ""same-hash"" },
  ""more"": false
}";

        private static CarSyncPull Pull() => JsonConvert.DeserializeObject<CarSyncPull>(PullJson, SdkJson.Settings);

        private static CarSyncSchema Schema() => new CarSyncSchema
        {
            Types = new List<CarSyncType>
            {
                new CarSyncType { Type = "GameData.VehicleCard", Short = "VehicleCard", IdField = "Id" },
                new CarSyncType { Type = "VehiclePerformance", Short = "VehiclePerformance" },
                new CarSyncType { Type = "Vehicles.Service.VehicleServiceCard", Short = "VehicleServiceCard" },
            },
        };

        [Fact]
        public void TheServerPullShapeReads()
        {
            var pull = Pull();
            pull.Items.Should().HaveCount(2);
            pull.Items[0].Hold.Should().Equal("unlockGem");
            pull.Items[0].Data["coin"]!.Value<int>().Should().Be(900);
            pull.Items[1].Create.Should().BeTrue();
            pull.Items[1].WaitingUnity.Should().BeTrue();
            pull.Deletes.Single().SourceGuid.Should().Be("bb");
            pull.Conflicts.Single().Unity!.Value<int>().Should().Be(60);
            pull.Unity["Same"].Should().Be("same-hash");
        }

        [Fact]
        public void OwnersFallBackToTheParentFieldAndThenTheDefault()
        {
            var owners = Pull().Owners;
            CarSyncPlan.OwnerOf(owners, "both", "VehicleServiceCard", "fuel.coin").Should().Be("console");
            CarSyncPlan.OwnerOf(owners, "both", "VehicleCard", "Persianname").Should().Be("unity");
            CarSyncPlan.OwnerOf(owners, "both", "VehicleCard", "coin").Should().Be("both");
            CarSyncPlan.OwnerOf(owners, "", "VehicleCard", "coin").Should().Be("both");
            CarSyncPlan.OwnerOf(null, "console", "VehicleCard", "coin").Should().Be("console");
        }

        [Fact]
        public void PullWritesOnlyChangedFieldsAndRespectsHoldsAndUnityOwners()
        {
            var pull = Pull();
            var item = pull.Items[0];
            var local = JObject.Parse(@"{ ""Id"": ""Hilux"", ""coin"": 500, ""unlockGem"": 60, ""Persianname"": ""محلی"", ""Description"": ""old"", ""unlockLevel"": 3 }");
            var merge = CarSyncPlan.Merge(local, item, path => CarSyncPlan.OwnerOf(pull.Owners, pull.DefaultOwner, "VehicleCard", path));
            merge.Applied.Should().BeEquivalentTo(new[] { "coin", "Description" });
            merge.Held.Should().Equal("unlockGem");
            merge.Kept.Should().Equal("Persianname");
            merge.Data["coin"]!.Value<int>().Should().Be(900);
            merge.Data["unlockGem"]!.Value<int>().Should().Be(60);
            merge.Data["Persianname"]!.Value<string>().Should().Be("محلی");
            merge.Data["unlockLevel"]!.Value<int>().Should().Be(3);
            merge.Data.ContainsKey("Description").Should().BeFalse();
            local["coin"]!.Value<int>().Should().Be(500);
        }

        [Fact]
        public void NestedFieldsAreWrittenInPlace()
        {
            var item = new CarSyncPullItem { AssetId = "svc", Type = "Vehicles.Service.VehicleServiceCard", Data = JObject.Parse(@"{ ""fuel"": { ""coin"": 300, ""gem"": 2 } }"), Fields = new List<string> { "fuel.coin" } };
            var local = JObject.Parse(@"{ ""fuel"": { ""coin"": 100, ""gem"": 1, ""seconds"": 5 }, ""garageMultiplier"": 1.5 }");
            var merge = CarSyncPlan.Merge(local, item, _ => "both");
            merge.Data["fuel"]!["coin"]!.Value<int>().Should().Be(300);
            merge.Data["fuel"]!["gem"]!.Value<int>().Should().Be(1);
            merge.Data["fuel"]!["seconds"]!.Value<int>().Should().Be(5);
            CarSyncPlan.Covers(new[] { "fuel" }, "fuel.coin").Should().BeTrue();
            CarSyncPlan.Covers(new[] { "fuel.coin" }, "fuel").Should().BeTrue();
            CarSyncPlan.Covers(new[] { "fuelX" }, "fuel").Should().BeFalse();
        }

        [Fact]
        public void ANewCardTakesAllServerData()
        {
            var item = Pull().Items[1];
            var merge = CarSyncPlan.Merge(new JObject { ["maxSpeedKmh"] = 0, ["mass"] = 1200 }, item, _ => "unity");
            merge.Data.Should().BeEquivalentTo(JObject.Parse(@"{ ""maxSpeedKmh"": 190 }"));
            CarSyncPlan.AssetPath(item).Should().Be("Assets/Perf/Perf_New.asset");
            CarSyncPlan.IsUnityGuid(item.AssetId).Should().BeTrue();
            CarSyncPlan.IsUnityGuid("3f2a1e0e-8c51-4bd1-9a0b-6b6c34c1d2e7").Should().BeFalse();
        }

        [Fact]
        public void PushSendsOnlyChangedCarCardsAndHoldsBackOnesWithNewerServerData()
        {
            JObject d(int coin) => new JObject { ["coin"] = coin };
            var locals = new[]
            {
                new CarSyncLocal("Same", "g1", "GameData.VehicleCard", "Assets/Cards", "Same", d(1), "same-hash"),
                new CarSyncLocal("Hilux", "g2", "GameData.VehicleCard", "Assets/Cards", "VehicleCard_Hilux", d(2), "h8"),
                new CarSyncLocal("Fresh", "g3", "GameData.VehicleCard", "Assets/Cards", "Fresh", d(3), "f1"),
                new CarSyncLocal("Other", "g4", "Some.OtherCard", "Assets/Cards", "Other", d(4), "o1"),
            };
            var plan = CarSyncPlan.PlanPush(locals, Pull(), Schema());
            plan.Push.Select(l => l.AssetId).Should().Equal("Fresh");
            plan.PullFirst.Select(l => l.AssetId).Should().Equal("Hilux");
            plan.Same.Select(l => l.AssetId).Should().Equal("Same");
            var body = CarSyncPlan.PushItem(plan.Push[0]);
            body["sourceGuid"]!.Value<string>().Should().Be("g3");
            body["data"]!["coin"]!.Value<int>().Should().Be(3);
        }

        [Fact]
        public void TheMetaGuidIsReplacedForCardsMadeInTheConsole()
        {
            var meta = "fileFormatVersion: 2\nguid: 11111111111111111111111111111111\nNativeFormatImporter:\n  mainObjectFileID: 11400000\n";
            var patched = CarSyncPlan.WithGuid(meta, "0123456789abcdef0123456789abcdef");
            patched.Should().Contain("guid: 0123456789abcdef0123456789abcdef\n");
            patched.Should().NotContain("1111111111");
            CarSyncPlan.WithGuid("no guid here", "x").Should().Be("no guid here");
            CarSyncPlan.ShortNames(Schema())["Vehicles.Service.VehicleServiceCard"].Should().Be("VehicleServiceCard");
        }
    }
}
