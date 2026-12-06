using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Editor
{
    public static class CarSyncOwners
    {
        public const string Unity = "unity";
        public const string Console = "console";
        public const string Both = "both";
    }

    public static class CarSyncFamilies
    {
        public const string All = "";
        public const string Car = "car";
        public const string Helicopter = "helicopter";
        public const string Weapon = "weapon";
        public const string Story = "story";
        public const string POI = "poi";
        public const string Dialogue = "dialogue";
        public const string Environment = "environment";
        public const string AI = "ai";
        public const string Effects = "effects";
        public const string UI = "ui";
        public const string Core = "core";
    }

    public sealed class CarSyncSchema
    {
        public List<CarSyncType> Types { get; set; } = new List<CarSyncType>();

        public Dictionary<string, string> Owners { get; set; } = new Dictionary<string, string>();

        public string DefaultOwner { get; set; } = CarSyncOwners.Both;

        public string ConflictMode { get; set; } = "ask";
    }

    public sealed class CarSyncType
    {
        public string Type { get; set; }

        public string Short { get; set; }

        public string IdField { get; set; }

        public bool ReadOnly { get; set; }

        public string Family { get; set; }
    }

    public sealed class CarSyncPull
    {
        public List<CarSyncPullItem> Items { get; set; } = new List<CarSyncPullItem>();

        public List<CarSyncDelete> Deletes { get; set; } = new List<CarSyncDelete>();

        public List<CarSyncConflict> Conflicts { get; set; } = new List<CarSyncConflict>();

        public Dictionary<string, string> Owners { get; set; } = new Dictionary<string, string>();

        public string DefaultOwner { get; set; } = CarSyncOwners.Both;

        public Dictionary<string, string> Unity { get; set; } = new Dictionary<string, string>();

        public Dictionary<string, string> Families { get; set; } = new Dictionary<string, string>();

        public bool More { get; set; }
    }

    public sealed class CarSyncPullItem
    {
        public string AssetId { get; set; }

        public string SourceGuid { get; set; }

        public string Type { get; set; }

        public string Folder { get; set; }

        public string Name { get; set; }

        public int Version { get; set; }

        public string Hash { get; set; }

        public JObject Data { get; set; }

        public List<string> Hold { get; set; } = new List<string>();

        public List<string> Fields { get; set; } = new List<string>();

        public bool Create { get; set; }

        public string Origin { get; set; }

        public bool WaitingUnity { get; set; }

        public string Family { get; set; }
    }

    public sealed class CarSyncDelete
    {
        public string AssetId { get; set; }

        public string SourceGuid { get; set; }

        public string Type { get; set; }

        public string Folder { get; set; }

        public string Name { get; set; }

        public string Family { get; set; }
    }

    public sealed class CarSyncConflict
    {
        public long Id { get; set; }

        public string AssetId { get; set; }

        public string CarId { get; set; }

        public string Type { get; set; }

        public string Name { get; set; }

        public string Field { get; set; }

        public JToken Base { get; set; }

        public JToken Console { get; set; }

        public JToken Unity { get; set; }

        public string ConsoleActor { get; set; }

        public string UnityActor { get; set; }

        public string Status { get; set; }

        public string Family { get; set; }
    }

    public sealed class CarSyncPushResult
    {
        public string AssetId { get; set; }

        public string Action { get; set; }

        public int Version { get; set; }

        public List<string> Taken { get; set; } = new List<string>();

        public List<string> Skipped { get; set; } = new List<string>();

        public List<string> Conflicts { get; set; } = new List<string>();

        public bool NeedsPull { get; set; }
    }

    public sealed class CarSyncPushAnswer
    {
        public bool DryRun { get; set; }

        public List<CarSyncPushResult> Results { get; set; } = new List<CarSyncPushResult>();
    }

    public sealed class CarSyncAckAnswer
    {
        public List<string> Acked { get; set; } = new List<string>();

        public List<string> Stale { get; set; } = new List<string>();

        public List<string> Missing { get; set; } = new List<string>();

        public List<string> Deleted { get; set; } = new List<string>();
    }

    public sealed class CarSyncLocal
    {
        public CarSyncLocal(string assetId, string guid, string type, string folder, string name, JObject data, string hash)
        {
            AssetId = assetId;
            Guid = guid;
            Type = type;
            Folder = folder;
            Name = name;
            Data = data;
            Hash = hash;
        }

        public string AssetId { get; }

        public string Guid { get; }

        public string Type { get; }

        public string Folder { get; }

        public string Name { get; }

        public JObject Data { get; }

        public string Hash { get; }
    }
}
