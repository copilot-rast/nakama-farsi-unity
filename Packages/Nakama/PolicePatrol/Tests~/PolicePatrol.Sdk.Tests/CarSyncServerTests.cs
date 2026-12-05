using System;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Assets;
using PolicePatrol.Sdk.Editor;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public sealed class CarSyncServerFactAttribute : FactAttribute
    {
        public CarSyncServerFactAttribute()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PP_GARAGE_IT_URL")) || string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PP_GARAGE_IT_API_KEY")))
            {
                Skip = "set PP_GARAGE_IT_URL and PP_GARAGE_IT_API_KEY (assets:read and assets:write) to run the Car Sync calls against a server with the garage editor";
            }
        }
    }

    public class CarSyncServerTests
    {
        private static readonly HttpClient Http = new HttpClient();

        private static async Task<T> Call<T>(HttpMethod method, string path, JObject body = null)
        {
            using (var request = new HttpRequestMessage(method, Environment.GetEnvironmentVariable("PP_GARAGE_IT_URL")!.TrimEnd('/') + "/v2/pp/garage/editor" + path))
            {
                request.Headers.Add("X-Api-Key", Environment.GetEnvironmentVariable("PP_GARAGE_IT_API_KEY"));
                if (body != null)
                {
                    request.Content = new StringContent(body.ToString(Formatting.None), Encoding.UTF8, "application/json");
                }

                using (var response = await Http.SendAsync(request))
                {
                    var text = await response.Content.ReadAsStringAsync();
                    response.IsSuccessStatusCode.Should().BeTrue(text);
                    return JsonConvert.DeserializeObject<T>(text, SdkJson.Settings);
                }
            }
        }

        [CarSyncServerFact]
        public async Task PushPullAckAndOwnersRoundTripWithTheServer()
        {
            var k = Guid.NewGuid().ToString("N").Substring(0, 10);
            var perf = Guid.NewGuid().ToString("N");
            var schema = await Call<CarSyncSchema>(HttpMethod.Get, "/schema");
            schema.Types.Select(t => t.Short).Should().Contain(new[] { "VehicleCard", "AssetCard", "VehiclePerformance" });
            schema.Types.Single(t => t.Short == "VehiclePerformance").IdField.Should().BeNullOrEmpty();

            var local = new CarSyncLocal(perf, perf, "VehiclePerformance", "Assets/CarSyncIt", "Perf_" + k, new JObject { ["maxSpeedKmh"] = 150, ["maxBrakeTorque"] = 30000 }, null);
            var first = await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(CarSyncPlan.PushItem(local)) });
            first.Results.Single().AssetId.Should().Be(perf);

            var pull = await Call<CarSyncPull>(HttpMethod.Get, "/pull");
            pull.Unity.Should().ContainKey(perf);
            pull.Unity[perf].Should().Be(AssetCanonicalJson.Hash(local.Data));
            pull.Items.Should().NotContain(i => i.AssetId == perf);
            var same = new CarSyncLocal(perf, perf, local.Type, local.Folder, local.Name, local.Data, AssetCanonicalJson.Hash(local.Data));
            CarSyncPlan.PlanPush(new[] { same }, pull, schema).Same.Should().ContainSingle();

            var changed = new CarSyncLocal(perf, perf, local.Type, local.Folder, local.Name, new JObject { ["maxSpeedKmh"] = 160, ["maxBrakeTorque"] = 30000 }, "x");
            var plan = CarSyncPlan.PlanPush(new[] { changed }, pull, schema);
            plan.Push.Should().ContainSingle();
            var second = await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(plan.Push.Select(CarSyncPlan.PushItem)) });
            second.Results.Single().Action.Should().NotBeNullOrEmpty();
            second.Results.Single().Version.Should().BeGreaterThan(first.Results.Single().Version);

            var ack = await Call<CarSyncAckAnswer>(HttpMethod.Post, "/ack", new JObject { ["items"] = new JArray(new JObject { ["assetId"] = perf, ["version"] = 1 }), ["deletes"] = new JArray() });
            ack.Stale.Should().Contain(perf);

            var cleanup = await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(), ["deletes"] = new JArray(perf) });
            cleanup.Should().NotBeNull();
        }

        [CarSyncServerFact]
        public async Task HelicopterCardsCarryTheirFamilyThroughPushAndPull()
        {
            const string perfType = "Modules.GamePlay.Actor.Vehicles.Helicopter.Scripts.HelicopterPerformance";
            var k = Guid.NewGuid().ToString("N").Substring(0, 10);
            var perf = Guid.NewGuid().ToString("N");
            var schema = await Call<CarSyncSchema>(HttpMethod.Get, "/schema");
            schema.Types.Single(t => t.Short == "HelicopterCard").Family.Should().Be(CarSyncFamilies.Helicopter);
            schema.Types.Single(t => t.Short == "HelicopterCard").IdField.Should().Be("id");
            schema.Types.Single(t => t.Short == "HelicopterPerformance").Family.Should().Be(CarSyncFamilies.Helicopter);
            schema.Types.Single(t => t.Short == "VehicleCard").Family.Should().Be(CarSyncFamilies.Car);

            var local = new CarSyncLocal(perf, perf, perfType, "Assets/Common/Config/Helicopter", "HelicopterPerformance_" + k, new JObject { ["forwardSpeedKmh"] = 150, ["acceleration"] = 9 }, null);
            var first = await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(CarSyncPlan.PushItem(local)) });
            first.Results.Single().AssetId.Should().Be(perf);
            try
            {
                var pull = await Call<CarSyncPull>(HttpMethod.Get, "/pull");
                pull.Unity.Should().ContainKey(perf);
                CarSyncPlan.FamilyOf(perf, perfType, local.Folder, schema, pull).Should().Be(CarSyncFamilies.Helicopter);
                var changed = new CarSyncLocal(perf, perf, perfType, local.Folder, local.Name, new JObject { ["forwardSpeedKmh"] = 160, ["acceleration"] = 9 }, "x");
                var cars = CarSyncPlan.PlanPush(new[] { changed }.Where(l => CarSyncPlan.InFamily(CarSyncFamilies.Car, CarSyncPlan.FamilyOf(l.AssetId, l.Type, l.Folder, schema, pull))), CarSyncPlan.ForFamily(pull, schema, CarSyncFamilies.Car), schema);
                cars.Push.Should().BeEmpty();
                var helis = CarSyncPlan.PlanPush(new[] { changed }.Where(l => CarSyncPlan.InFamily(CarSyncFamilies.Helicopter, CarSyncPlan.FamilyOf(l.AssetId, l.Type, l.Folder, schema, pull))), CarSyncPlan.ForFamily(pull, schema, CarSyncFamilies.Helicopter), schema);
                helis.Push.Should().ContainSingle();
                var dry = await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(helis.Push.Select(CarSyncPlan.PushItem)), ["dryRun"] = true });
                dry.Results.Single().AssetId.Should().Be(perf);
                var after = await Call<CarSyncPull>(HttpMethod.Get, "/pull");
                after.Unity[perf].Should().Be(pull.Unity[perf]);
            }
            finally
            {
                await Call<CarSyncPushAnswer>(HttpMethod.Post, "/push", new JObject { ["items"] = new JArray(), ["deletes"] = new JArray(perf) });
            }
        }
    }
}
