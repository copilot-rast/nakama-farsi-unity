using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Editor
{
    public sealed class CarSyncMerge
    {
        public CarSyncMerge(JObject data, IReadOnlyList<string> applied, IReadOnlyList<string> held, IReadOnlyList<string> kept)
        {
            Data = data;
            Applied = applied;
            Held = held;
            Kept = kept;
        }

        public JObject Data { get; }

        public IReadOnlyList<string> Applied { get; }

        public IReadOnlyList<string> Held { get; }

        public IReadOnlyList<string> Kept { get; }
    }

    public sealed class CarSyncPushPlan
    {
        public CarSyncPushPlan(IReadOnlyList<CarSyncLocal> push, IReadOnlyList<CarSyncLocal> pullFirst, IReadOnlyList<CarSyncLocal> same)
        {
            Push = push;
            PullFirst = pullFirst;
            Same = same;
        }

        public IReadOnlyList<CarSyncLocal> Push { get; }

        public IReadOnlyList<CarSyncLocal> PullFirst { get; }

        public IReadOnlyList<CarSyncLocal> Same { get; }
    }

    public static class CarSyncPlan
    {
        public static string OwnerOf(IDictionary<string, string> owners, string defaultOwner, string shortName, string path)
        {
            var fallback = string.IsNullOrEmpty(defaultOwner) ? CarSyncOwners.Both : defaultOwner;
            if (owners == null || string.IsNullOrEmpty(path))
            {
                return fallback;
            }

            var key = path;
            while (true)
            {
                if (owners.TryGetValue(shortName + "." + key, out var owner) && !string.IsNullOrEmpty(owner))
                {
                    return owner;
                }

                var dot = key.LastIndexOf('.');
                if (dot <= 0)
                {
                    return fallback;
                }

                key = key.Substring(0, dot);
            }
        }

        public static Dictionary<string, string> ShortNames(CarSyncSchema schema) =>
            (schema?.Types ?? new List<CarSyncType>()).Where(t => !string.IsNullOrEmpty(t.Type)).GroupBy(t => t.Type).ToDictionary(g => g.Key, g => g.First().Short ?? g.Key);

        public static JToken Get(JObject doc, string path)
        {
            JToken cur = doc;
            foreach (var part in path.Split('.'))
            {
                if (!(cur is JObject obj) || !obj.TryGetValue(part, out cur))
                {
                    return null;
                }
            }

            return cur;
        }

        public static void Set(JObject doc, string path, JToken value)
        {
            var parts = path.Split('.');
            var cur = doc;
            for (var i = 0; i < parts.Length - 1; i++)
            {
                if (!(cur[parts[i]] is JObject next))
                {
                    if (value == null)
                    {
                        return;
                    }

                    next = new JObject();
                    cur[parts[i]] = next;
                }

                cur = next;
            }

            var last = parts[parts.Length - 1];
            if (value == null)
            {
                cur.Remove(last);
            }
            else
            {
                cur[last] = value.DeepClone();
            }
        }

        public static bool Covers(IEnumerable<string> fields, string path) =>
            fields != null && fields.Any(f => f == path || path.StartsWith(f + ".", StringComparison.Ordinal) || f.StartsWith(path + ".", StringComparison.Ordinal));

        public static CarSyncMerge Merge(JObject local, CarSyncPullItem item, Func<string, string> owner)
        {
            if (item.Create || local == null)
            {
                var all = (JObject)(item.Data ?? new JObject()).DeepClone();
                return new CarSyncMerge(all, all.Properties().Select(p => p.Name).ToList(), new List<string>(), new List<string>());
            }

            var data = (JObject)local.DeepClone();
            var applied = new List<string>();
            var held = new List<string>();
            var kept = new List<string>();
            foreach (var field in (item.Fields ?? new List<string>()).Distinct())
            {
                if (Covers(item.Hold, field))
                {
                    held.Add(field);
                    continue;
                }

                if (owner != null && owner(field) == CarSyncOwners.Unity)
                {
                    kept.Add(field);
                    continue;
                }

                Set(data, field, item.Data == null ? null : Get(item.Data, field));
                applied.Add(field);
            }

            return new CarSyncMerge(data, applied, held, kept);
        }

        public static CarSyncPushPlan PlanPush(IEnumerable<CarSyncLocal> locals, CarSyncPull pull, CarSyncSchema schema)
        {
            var types = new HashSet<string>((schema?.Types ?? new List<CarSyncType>()).Select(t => t.Type));
            var waiting = new HashSet<string>((pull?.Items ?? new List<CarSyncPullItem>()).Select(i => i.AssetId));
            var known = pull?.Unity ?? new Dictionary<string, string>();
            var push = new List<CarSyncLocal>();
            var first = new List<CarSyncLocal>();
            var same = new List<CarSyncLocal>();
            foreach (var local in locals ?? Enumerable.Empty<CarSyncLocal>())
            {
                if (!types.Contains(local.Type))
                {
                    continue;
                }

                if (known.TryGetValue(local.AssetId, out var hash) && hash == local.Hash)
                {
                    same.Add(local);
                    continue;
                }

                if (waiting.Contains(local.AssetId))
                {
                    first.Add(local);
                    continue;
                }

                push.Add(local);
            }

            return new CarSyncPushPlan(push, first, same);
        }

        public static string FamilyOf(string assetId, string type, string folder, CarSyncSchema schema, CarSyncPull pull)
        {
            if (assetId != null && pull?.Families != null && pull.Families.TryGetValue(assetId, out var known) && !string.IsNullOrEmpty(known))
            {
                return known;
            }

            var dir = (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            if (AISettingFolders.Any(f => dir == f || dir.StartsWith(f + "/", StringComparison.Ordinal)))
            {
                return CarSyncFamilies.AI;
            }

            var byType = (schema?.Types ?? new List<CarSyncType>()).FirstOrDefault(t => t.Type == type && !string.IsNullOrEmpty(t.Family));
            if (byType != null)
            {
                return byType.Family;
            }

            foreach (var part in (folder ?? string.Empty).Replace('\\', '/').Split('/').Reverse())
            {
                if (part.StartsWith("Helicopter_", StringComparison.Ordinal))
                {
                    return CarSyncFamilies.Helicopter;
                }

                if (part.StartsWith("Vehicle_", StringComparison.Ordinal))
                {
                    return CarSyncFamilies.Car;
                }
            }

            var path = (folder ?? string.Empty).Replace('\\', '/').TrimEnd('/');
            if (path == POIFolder || path.StartsWith(POIFolder + "/", StringComparison.Ordinal))
            {
                return CarSyncFamilies.POI;
            }

            return CarSyncFamilies.All;
        }

        public const string WeaponFolder = "Assets/Modules/GameData/Guns/Data";
        public const string ChapterFolder = "Assets/Common/Config/Chapter Card";
        public const string MissionFolder = "Assets/Common/Config/Mission";
        public const string POIFolder = "Assets/Common/Config/POI";
        public const string DialogueFolder = "Assets/Common/Config/Dialogue Card";
        public const string WeatherFolder = "Assets/Common/Config/Weather Card";
        public const string TrafficFolder = "Assets/Common/Config/Traffic Card";
        public const string CutSceneFolder = "Assets/Common/Config/CutScene Card";
        public const string CameraFolder = "Assets/Common/Config/Camera Settings";
        public const string AICarFolder = "Assets/Common/Config/Vehicle Config";
        public const string AIRoleFolder = "Assets/Common/Config/Vehicle AI Config";
        public const string DriveFolder = "Assets/Common/Settings/Driving Setting";
        public const string FreeRideFolder = "Assets/Common/Config/Freeride";
        public const string VehicleSettingFolder = "Assets/Common/Config/Vehicle Setting";
        public static readonly string[] AISettingFolders = { VehicleSettingFolder + "/Enemy", VehicleSettingFolder + "/Traffic", VehicleSettingFolder + "/Backup" };
        public const string EffectsFolder = "Assets/Common/Settings/Effects";
        public const string AudioFolder = "Assets/Common/Config/Audio";
        public const string DamageFolder = "Assets/Common/Config/DamageFactors";
        public const string UIFolder = "Assets/Common/Config/UI Toolkit";
        public const string MapIconFolder = "Assets/Common/Config/MapIconPreset";
        public const string UICardFolder = "Assets/UI/Cards";
        public const string StreamingFolder = "Assets/Modules/World/World Streaming/Config";
        public const string FollowCameraFolder = "Assets/Modules/GamePlay/CameraSystem/Config";
        public const string ShopBridgeFolder = "Assets/Scripts/UI/References/GalleryShopBridge/Data";
        public const string GunGalleryFolder = "Assets/Scripts/UI/References/GunGallery/Data";
        public static readonly string[] CoreFolders =
        {
            "Assets/Common/Config/Database/Resources", "Assets/Common/Config/Statistics/Resources", "Assets/Common/Config/Tester Access", StreamingFolder,
            "Assets/Common/Config/Back Up", FollowCameraFolder, CutSceneFolder + "/Resources", "Assets/Common/Config/CarGalleryGarage", ShopBridgeFolder, GunGalleryFolder,
            "Assets/Common/Config/InstituteQuiz"
        };
        public const string GunLookFolder = "Assets/Common/Config/GunVisual";
        public const string GunSoundFolder = "Assets/Common/Config/GunSFX";
        public const string GunAimingFolder = "Assets/Common/Config/GunAiming";
        public const string GunSettingsFolder = "Assets/Common/Settings/Gun Settings";
        public const string AimConfigFolder = "Assets/Modules/GamePlay/Shooting/Aiming";

        public static string TitleOf(string family) =>
            family == CarSyncFamilies.Helicopter ? "Helicopter Sync" : family == CarSyncFamilies.Car ? "Car Sync" : family == CarSyncFamilies.Weapon ? "Weapon Sync" : family == CarSyncFamilies.Story ? "Story Sync" : family == CarSyncFamilies.POI ? "POI Sync" : family == CarSyncFamilies.Environment ? "Environment Sync" : family == CarSyncFamilies.AI ? "AI Car Sync" : family == CarSyncFamilies.Effects ? "Effects Sync" : family == CarSyncFamilies.UI ? "UI Sync" : family == CarSyncFamilies.Core ? "Core Sync" : family == CarSyncFamilies.Dialogue ? "Dialogue Sync" : "Garage Sync";

        public static string ConsolePath(string family) =>
            family == CarSyncFamilies.Helicopter ? "Helicopter › the helicopter › Sync" : family == CarSyncFamilies.Car ? "Car › the car › Sync" : family == CarSyncFamilies.Weapon ? "Weapon › the weapon › Sync"
            : family == CarSyncFamilies.Story ? "Story › the chapter, level or mission › Sync"
            : family == CarSyncFamilies.POI ? "Points of interest › the place › Sync"
            : family == CarSyncFamilies.Dialogue ? "Dialogues › the dialogue › Sync"
            : family == CarSyncFamilies.Environment ? "Weather and traffic › the card › Sync"
            : family == CarSyncFamilies.AI ? "AI cars › the card › Sync" : family == CarSyncFamilies.Effects ? "Effects and sound › the card › Sync" : family == CarSyncFamilies.UI ? "User interface › the card › Sync" : family == CarSyncFamilies.Core ? "Game settings › the card › Sync" : "Car, Helicopter, Weapon, Story, Points of interest, Dialogues, Weather and traffic, AI cars, Effects and sound, User interface or Game settings › the item › Sync";

        public static string NounOf(string family) =>
            family == CarSyncFamilies.Helicopter ? "helicopter" : family == CarSyncFamilies.Car ? "car" : family == CarSyncFamilies.Weapon ? "weapon" : family == CarSyncFamilies.Story ? "story" : family == CarSyncFamilies.POI ? "POI" : family == CarSyncFamilies.Environment ? "environment" : family == CarSyncFamilies.AI ? "AI car" : family == CarSyncFamilies.Effects ? "effect" : family == CarSyncFamilies.UI ? "UI card" : family == CarSyncFamilies.Core ? "game settings card" : family == CarSyncFamilies.Dialogue ? "dialogue" : "garage";

        public static string MissingFolder(string family, IEnumerable<string> folders)
        {
            var need = new List<string>();
            if (family == CarSyncFamilies.Car || family == CarSyncFamilies.Helicopter || family == CarSyncFamilies.All)
            {
                need.Add(CameraFolder);
            }

            if (family == CarSyncFamilies.Weapon || family == CarSyncFamilies.All)
            {
                need.Add(WeaponFolder);
                need.Add(GunLookFolder);
                need.Add(GunSoundFolder);
                need.Add(GunAimingFolder);
                need.Add(GunSettingsFolder);
                need.Add(AimConfigFolder);
            }

            if (family == CarSyncFamilies.Story || family == CarSyncFamilies.All)
            {
                need.Add(ChapterFolder);
                need.Add(MissionFolder);
            }

            if (family == CarSyncFamilies.POI || family == CarSyncFamilies.All)
            {
                need.Add(POIFolder);
            }

            if (family == CarSyncFamilies.Dialogue || family == CarSyncFamilies.All)
            {
                need.Add(DialogueFolder);
            }

            if (family == CarSyncFamilies.Environment || family == CarSyncFamilies.All)
            {
                need.Add(WeatherFolder);
                need.Add(TrafficFolder);
                need.Add(CutSceneFolder);
            }

            if (family == CarSyncFamilies.UI || family == CarSyncFamilies.All)
            {
                need.Add(UIFolder);
                need.Add(MapIconFolder);
                need.Add(UICardFolder);
            }

            if (family == CarSyncFamilies.Effects || family == CarSyncFamilies.All)
            {
                need.Add(EffectsFolder);
                need.Add(AudioFolder);
                need.Add(DamageFolder);
            }

            if (family == CarSyncFamilies.AI || family == CarSyncFamilies.All)
            {
                need.Add(AICarFolder);
                need.Add(AIRoleFolder);
                need.Add(DriveFolder);
                need.Add(FreeRideFolder);
                need.Add(VehicleSettingFolder);
                need.Add(CameraFolder);
            }

            if (family == CarSyncFamilies.Core || family == CarSyncFamilies.All)
            {
                need.AddRange(CoreFolders);
            }

            var list = (folders ?? Enumerable.Empty<string>()).Select(f => (f ?? string.Empty).Trim().TrimEnd('/')).Where(f => f.Length > 0).ToList();
            return need.FirstOrDefault(n => !list.Any(f => n == f || n.StartsWith(f + "/", StringComparison.Ordinal)));
        }

        public static bool InFamily(string filter, string family) =>
            string.IsNullOrEmpty(filter) || filter == family;

        public static CarSyncPull ForFamily(CarSyncPull pull, CarSyncSchema schema, string filter)
        {
            pull = pull ?? new CarSyncPull();
            if (string.IsNullOrEmpty(filter))
            {
                return pull;
            }

            string Fam(string given, string assetId, string type, string folder) =>
                string.IsNullOrEmpty(given) ? FamilyOf(assetId, type, folder, schema, pull) : given;

            return new CarSyncPull
            {
                Items = pull.Items.Where(i => Fam(i.Family, i.AssetId, i.Type, i.Folder) == filter).ToList(),
                Deletes = pull.Deletes.Where(d => Fam(d.Family, d.AssetId, d.Type, d.Folder) == filter).ToList(),
                Conflicts = pull.Conflicts.Where(c => Fam(c.Family, c.AssetId, c.Type, null) == filter).ToList(),
                Owners = pull.Owners,
                DefaultOwner = pull.DefaultOwner,
                Unity = pull.Unity,
                Families = pull.Families,
                More = pull.More,
            };
        }

        public static JObject PushItem(CarSyncLocal local) => new JObject
        {
            ["assetId"] = local.AssetId,
            ["sourceGuid"] = local.Guid,
            ["type"] = local.Type,
            ["folder"] = local.Folder,
            ["name"] = local.Name,
            ["data"] = local.Data,
        };

        public static string AssetPath(CarSyncPullItem item)
        {
            var folder = (item.Folder ?? string.Empty).Trim().TrimEnd('/');
            var name = string.Join("_", (item.Name ?? item.AssetId ?? "Asset").Trim().Split(System.IO.Path.GetInvalidFileNameChars()));
            return (folder.Length == 0 ? "Assets" : folder) + "/" + name + ".asset";
        }

        public static bool IsUnityGuid(string id) =>
            id != null && id.Length == 32 && id.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

        public static string WithGuid(string meta, string guid)
        {
            var lines = (meta ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith("guid:", StringComparison.Ordinal))
                {
                    lines[i] = "guid: " + guid;
                    return string.Join("\n", lines);
                }
            }

            return meta;
        }
    }
}
