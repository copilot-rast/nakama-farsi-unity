using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Editor
{
    public sealed class CarSyncApi
    {
        public const string BasePath = "/v2/pp/garage/editor";

        private readonly AssetSyncSettings _settings;

        public CarSyncApi(AssetSyncSettings settings)
        {
            _settings = settings;
        }

        public Task<CarSyncSchema> SchemaAsync() =>
            EditorApiClient.SendJsonAsync<CarSyncSchema>(_settings, HttpMethod.Get, BasePath + "/schema", null);

        public Task<CarSyncPull> PullAsync() =>
            EditorApiClient.SendJsonAsync<CarSyncPull>(_settings, HttpMethod.Get, BasePath + "/pull", null);

        public Task<CarSyncAckAnswer> AckAsync(JArray items, JArray deletes) =>
            EditorApiClient.SendJsonAsync<CarSyncAckAnswer>(_settings, HttpMethod.Post, BasePath + "/ack", new JObject { ["items"] = items, ["deletes"] = deletes });

        public Task<CarSyncPushAnswer> PushAsync(JArray items, bool dryRun)
        {
            var body = new JObject { ["items"] = items };
            if (dryRun)
            {
                body["dryRun"] = true;
            }

            return EditorApiClient.SendJsonAsync<CarSyncPushAnswer>(_settings, HttpMethod.Post, BasePath + "/push", body);
        }
    }
}
