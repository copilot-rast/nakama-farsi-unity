using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Assets;
using PolicePatrol.Sdk.Editor;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class CarSyncFamilyTests
    {
        private const string PullJson = @"{
  ""items"": [
    { ""assetId"": ""Hilux"", ""type"": ""GameData.VehicleCard"", ""folder"": ""Assets/Common/Config/Vehicle Card"", ""name"": ""VehicleCard_Hilux"", ""version"": 2, ""data"": { ""coin"": 1 }, ""fields"": [""coin""], ""family"": ""car"" },
    { ""assetId"": ""AS-350"", ""type"": ""GameData.HelicopterCard"", ""folder"": ""Assets/Common/Config/Helicopter/Cards"", ""name"": ""HelicopterCard_AS-350"", ""version"": 3, ""data"": { ""coin"": 2 }, ""fields"": [""coin""], ""family"": ""helicopter"" },
    { ""assetId"": ""part-h"", ""type"": ""AssetData.Cards.AssetCard"", ""folder"": ""Assets/Common/Config/Asset/Helicopter_AS-350/Speed"", ""name"": ""AS-350_Speed_1"", ""version"": 1, ""data"": {}, ""fields"": [""title""] },
    { ""assetId"": ""part-c"", ""type"": ""AssetData.Cards.AssetCard"", ""folder"": ""Assets/Common/Config/Asset/Vehicle_Hilux/Engine"", ""name"": ""Hilux_Engine_1"", ""version"": 1, ""data"": {}, ""fields"": [""title""] }
  ],
  ""deletes"": [ { ""assetId"": ""old-h"", ""type"": ""AssetData.Cards.AssetCollectionCard"", ""folder"": ""Assets/Common/Config/AssetCollection/Helicopter_H130"", ""name"": ""Old"", ""family"": ""helicopter"" } ],
  ""conflicts"": [
    { ""id"": 9, ""assetId"": ""AS-350"", ""type"": ""GameData.HelicopterCard"", ""field"": ""coin"", ""console"": 2, ""unity"": 3, ""status"": ""open"", ""family"": ""helicopter"" },
    { ""id"": 10, ""assetId"": ""Hilux"", ""type"": ""GameData.VehicleCard"", ""field"": ""coin"", ""console"": 1, ""unity"": 4, ""status"": ""open"" }
  ],
  ""families"": { ""Hilux"": ""car"", ""AS-350"": ""helicopter"", ""perf-shared"": ""helicopter"" },
  ""unity"": {},
  ""more"": false
}";

        private static CarSyncPull Pull() => JsonConvert.DeserializeObject<CarSyncPull>(PullJson, SdkJson.Settings);

        private static CarSyncSchema Schema() => new CarSyncSchema
        {
            Types = new List<CarSyncType>
            {
                new CarSyncType { Type = "GameData.VehicleCard", Short = "VehicleCard", IdField = "Id", Family = "car" },
                new CarSyncType { Type = "GameData.HelicopterCard", Short = "HelicopterCard", IdField = "id", Family = "helicopter" },
                new CarSyncType { Type = "Modules.GamePlay.Actor.Vehicles.Helicopter.Scripts.HelicopterPerformance", Short = "HelicopterPerformance", Family = "helicopter" },
                new CarSyncType { Type = "AssetData.Cards.AssetCard", Short = "AssetCard", IdField = "id" },
                new CarSyncType { Type = "AssetData.Cards.AssetCollectionCard", Short = "AssetCollectionCard", IdField = "id" },
            },
        };

        [Fact]
        public void TheFamilyFieldsRead()
        {
            var pull = Pull();
            pull.Items[1].Family.Should().Be(CarSyncFamilies.Helicopter);
            pull.Deletes.Single().Family.Should().Be(CarSyncFamilies.Helicopter);
            pull.Conflicts[0].Family.Should().Be(CarSyncFamilies.Helicopter);
            pull.Families["perf-shared"].Should().Be(CarSyncFamilies.Helicopter);
            var schema = JsonConvert.DeserializeObject<CarSyncSchema>(@"{ ""types"": [ { ""type"": ""GameData.HelicopterCard"", ""short"": ""HelicopterCard"", ""idField"": ""id"", ""family"": ""helicopter"" } ] }", SdkJson.Settings);
            schema.Types.Single().Family.Should().Be(CarSyncFamilies.Helicopter);
        }

        [Fact]
        public void TheFamilyComesFromTheServerThenTheTypeThenTheFolder()
        {
            var schema = Schema();
            var pull = Pull();
            CarSyncPlan.FamilyOf("perf-shared", "AssetData.Cards.AssetCard", "Assets/Elsewhere", schema, pull).Should().Be(CarSyncFamilies.Helicopter);
            CarSyncPlan.FamilyOf("new-perf", "Modules.GamePlay.Actor.Vehicles.Helicopter.Scripts.HelicopterPerformance", "Assets/X", schema, pull).Should().Be(CarSyncFamilies.Helicopter);
            CarSyncPlan.FamilyOf("p1", "AssetData.Cards.AssetCard", "Assets/Common/Config/Asset/Helicopter_H130/Speed", schema, pull).Should().Be(CarSyncFamilies.Helicopter);
            CarSyncPlan.FamilyOf("p2", "AssetData.Cards.AssetCollectionCard", "Assets/Common/Config/AssetCollection/Vehicle_LandCruiser2007(Pickup)", schema, pull).Should().Be(CarSyncFamilies.Car);
            CarSyncPlan.FamilyOf("p3", "AssetData.Cards.AssetCard", "Assets\\Common\\Config\\Asset\\Vehicle_Cerato", schema, pull).Should().Be(CarSyncFamilies.Car);
            CarSyncPlan.FamilyOf("p4", "AssetData.Cards.AssetCard", "Assets/Common/Config/Asset/Shared", schema, pull).Should().Be(CarSyncFamilies.All);
        }

        [Fact]
        public void WeaponCardsAreTheirOwnFamilyAndNeedTheGunsFolder()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "GameData.GunCard", Short = "GunCard", IdField = "id", Family = "weapon" });
            schema.Types.Add(new CarSyncType { Type = "Modules.GamePlay.Shooting.Weapons.Configs.GunConfig", Short = "GunConfig", Family = "weapon" });
            CarSyncPlan.FamilyOf("gun-handgun-p226", "GameData.GunCard", "Assets/Modules/GameData/Guns/Data", schema, Pull()).Should().Be(CarSyncFamilies.Weapon);
            CarSyncPlan.FamilyOf("cfg", "Modules.GamePlay.Shooting.Weapons.Configs.GunConfig", "Assets/Modules/GameData/Guns/Data/Configs", schema, Pull()).Should().Be(CarSyncFamilies.Weapon);
            CarSyncPlan.TitleOf(CarSyncFamilies.Weapon).Should().Be("Weapon Sync");
            CarSyncPlan.MissingFolder(CarSyncFamilies.Weapon, new[] { "Assets/Common/Config" }).Should().Be(CarSyncPlan.WeaponFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Weapon, new[] { "Assets/Modules/GameData/Guns/" }).Should().Be(CarSyncPlan.GunLookFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Weapon, new[] { "Assets/Modules/GameData/Guns/Data", "Assets/Common/Config" }).Should().Be(CarSyncPlan.GunSettingsFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Weapon, new[] { "Assets/Modules/GameData/Guns/Data", "Assets/Common/Config", "Assets/Common/Settings/Gun Settings" }).Should().Be(CarSyncPlan.AimConfigFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Weapon, new[] { "Assets/Modules/GameData/Guns", "Assets/Common/Config", "Assets/Common/Settings", "Assets/Modules/GamePlay/Shooting/Aiming" }).Should().BeNull();
            CarSyncPlan.MissingFolder(CarSyncFamilies.Car, new[] { "Assets/Common/Config" }).Should().BeNull();
        }

        [Fact]
        public void StoryCardsAreTheirOwnFamilyAndNeedTheChapterAndMissionFolders()
        {
            var schema = Schema();
            foreach (var type in new[] { "Chapters.ChapterCard", "Levels.LevelCard", "Missions.MissionCard", "Missions.MissionVehicleSettingsCard", "Missions.MissionHelicopterSettingsCard" })
            {
                schema.Types.Add(new CarSyncType { Type = type, Short = type.Split('.').Last(), Family = "story" });
            }

            CarSyncPlan.FamilyOf("chapter-close-beta-01", "Chapters.ChapterCard", CarSyncPlan.ChapterFolder, schema, Pull()).Should().Be(CarSyncFamilies.Story);
            CarSyncPlan.FamilyOf("guid1", "Missions.MissionVehicleSettingsCard", CarSyncPlan.MissionFolder + "/Main", schema, Pull()).Should().Be(CarSyncFamilies.Story);
            CarSyncPlan.TitleOf(CarSyncFamilies.Story).Should().Be("Story Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.Story).Should().Be("story");
            CarSyncPlan.MissingFolder(CarSyncFamilies.Story, new[] { "Assets/Common/Config/Chapter Card" }).Should().Be(CarSyncPlan.MissionFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Story, new[] { "Assets/Common/Config/Mission" }).Should().Be(CarSyncPlan.ChapterFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Story, new[] { "Assets/Common/Config/" }).Should().BeNull();
            CarSyncPlan.MissingFolder(CarSyncFamilies.All, new[] { "Assets/Common/Config" }).Should().Be(CarSyncPlan.WeaponFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.All, new[] { "Assets/Common/Config", "Assets/Common/Settings", "Assets/Modules/GameData/Guns" }).Should().Be(CarSyncPlan.AimConfigFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.All, new[] { "Assets/Common/Config", "Assets/Common/Settings", "Assets/Modules/GameData/Guns", "Assets/Modules/GamePlay/Shooting/Aiming" }).Should().Be(CarSyncPlan.UICardFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.All, new[] { "Assets/Common/Config", "Assets/Common/Settings", "Assets/Modules/GameData/Guns", "Assets/Modules/GamePlay/Shooting/Aiming", "Assets/UI/Cards" }).Should().Be(CarSyncPlan.StreamingFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.All, new[] { "Assets/Common/Config", "Assets/Common/Settings", "Assets/Modules/GameData/Guns", "Assets/Modules/GamePlay/Shooting/Aiming", "Assets/UI/Cards", "Assets/Modules/World", "Assets/Modules/GamePlay/CameraSystem", "Assets/Scripts/UI/References" }).Should().BeNull();
        }

        [Fact]
        public void POICardsAndTheirIdentityCardsAreThePOIFamilyAndNeedThePOIFolder()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "POIs.POICard", Short = "POICard", Family = "poi" });

            CarSyncPlan.FamilyOf("guid1", "POIs.POICard", CarSyncPlan.POIFolder + "/GasStation", schema, Pull()).Should().Be(CarSyncFamilies.POI);
            CarSyncPlan.FamilyOf("guid2", "AssetData.Cards.AssetCard", CarSyncPlan.POIFolder + "/HeliPad", schema, Pull()).Should().Be(CarSyncFamilies.POI);
            CarSyncPlan.FamilyOf("guid3", "AssetData.Cards.AssetCard", "Assets/Common/Config/POIExtra", schema, Pull()).Should().Be(CarSyncFamilies.All);
            CarSyncPlan.TitleOf(CarSyncFamilies.POI).Should().Be("POI Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.POI).Should().Be("POI");
            CarSyncPlan.MissingFolder(CarSyncFamilies.POI, new[] { "Assets/Common/Config/Mission" }).Should().Be(CarSyncPlan.POIFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.POI, new[] { "Assets/Common/Config/POI/" }).Should().BeNull();
        }

        [Fact]
        public void DialogueCardsAreTheirOwnFamilyAndNeedTheDialogueFolder()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "Missions.MissionDialogueCard", Short = "MissionDialogueCard", Family = "dialogue" });

            CarSyncPlan.FamilyOf("guid1", "Missions.MissionDialogueCard", CarSyncPlan.DialogueFolder + "/GameIntro", schema, Pull()).Should().Be(CarSyncFamilies.Dialogue);
            CarSyncPlan.TitleOf(CarSyncFamilies.Dialogue).Should().Be("Dialogue Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.Dialogue).Should().Be("dialogue");
            CarSyncPlan.MissingFolder(CarSyncFamilies.Dialogue, new[] { "Assets/Common/Config/POI" }).Should().Be(CarSyncPlan.DialogueFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Dialogue, new[] { "Assets/Common/Config" }).Should().BeNull();
        }

        [Fact]
        public void EnvironmentCardsAreTheirOwnFamilyAndNeedTheirFolders()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "Missions.TrafficCard", Short = "TrafficCard", Family = "environment" });
            schema.Types.Add(new CarSyncType { Type = "Missions.CutSceneLiveConfig", Short = "CutSceneLiveConfig", Family = "environment" });

            CarSyncPlan.FamilyOf("guid1", "Missions.TrafficCard", CarSyncPlan.TrafficFolder, schema, Pull()).Should().Be(CarSyncFamilies.Environment);
            CarSyncPlan.FamilyOf("guid2", "Missions.CutSceneLiveConfig", CarSyncPlan.CutSceneFolder, schema, Pull()).Should().Be(CarSyncFamilies.Environment);
            CarSyncPlan.TitleOf(CarSyncFamilies.Environment).Should().Be("Environment Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.Environment).Should().Be("environment");
            CarSyncPlan.MissingFolder(CarSyncFamilies.Environment, new[] { CarSyncPlan.WeatherFolder }).Should().Be(CarSyncPlan.TrafficFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Environment, new[] { CarSyncPlan.WeatherFolder, CarSyncPlan.TrafficFolder }).Should().Be(CarSyncPlan.CutSceneFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Environment, new[] { "Assets/Common/Config" }).Should().BeNull();
        }

        [Fact]
        public void AIVehicleSettingsAndTheirCamerasBelongToAICarSync()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "Vehicles.Config.VehicleSettings", Short = "VehicleSettings", Family = "car" });
            schema.Types.Add(new CarSyncType { Type = "Vehicles.Config.VehicleCameraSettings", Short = "VehicleCameraSettings", Family = "car" });
            var pull = Pull();
            pull.Families["enemy-cam"] = CarSyncFamilies.AI;

            CarSyncPlan.FamilyOf("enemy-vs", "Vehicles.Config.VehicleSettings", CarSyncPlan.VehicleSettingFolder + "/Enemy", schema, pull).Should().Be(CarSyncFamilies.AI);
            CarSyncPlan.FamilyOf("backup-vs", "Vehicles.Config.VehicleSettings", "Assets\\Common\\Config\\Vehicle Setting\\Backup", schema, pull).Should().Be(CarSyncFamilies.AI);
            CarSyncPlan.FamilyOf("test-vs", "Vehicles.Config.VehicleSettings", CarSyncPlan.VehicleSettingFolder + "/Test", schema, pull).Should().Be(CarSyncFamilies.Car);
            CarSyncPlan.FamilyOf("player-vs", "Vehicles.Config.VehicleSettings", CarSyncPlan.VehicleSettingFolder, schema, pull).Should().Be(CarSyncFamilies.Car);
            CarSyncPlan.FamilyOf("enemy-cam", "Vehicles.Config.VehicleCameraSettings", CarSyncPlan.CameraFolder + "/VehicleCar", schema, pull).Should().Be(CarSyncFamilies.AI);
            CarSyncPlan.FamilyOf("player-cam", "Vehicles.Config.VehicleCameraSettings", CarSyncPlan.CameraFolder + "/VehicleCar", schema, pull).Should().Be(CarSyncFamilies.Car);
            CarSyncPlan.InFamily(CarSyncFamilies.Car, CarSyncPlan.FamilyOf("enemy-cam", "Vehicles.Config.VehicleCameraSettings", CarSyncPlan.CameraFolder, schema, pull)).Should().BeFalse();
            CarSyncPlan.MissingFolder(CarSyncFamilies.AI, new[] { CarSyncPlan.AICarFolder, CarSyncPlan.AIRoleFolder, CarSyncPlan.DriveFolder, CarSyncPlan.FreeRideFolder }).Should().Be(CarSyncPlan.VehicleSettingFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.AI, new[] { CarSyncPlan.AICarFolder, CarSyncPlan.AIRoleFolder, CarSyncPlan.DriveFolder, CarSyncPlan.FreeRideFolder, CarSyncPlan.VehicleSettingFolder }).Should().Be(CarSyncPlan.CameraFolder);
        }

        [Fact]
        public void AICardsAreTheirOwnFamilyAndNeedTheirFolders()
        {
            var schema = Schema();
            schema.Types.Add(new CarSyncType { Type = "VehicleAI.VehicleConfig", Short = "VehicleConfig", Family = "ai" });
            schema.Types.Add(new CarSyncType { Type = "FreeRide.FreeRideMissionConfig", Short = "FreeRideMissionConfig", Family = "ai" });

            CarSyncPlan.FamilyOf("guid1", "VehicleAI.VehicleConfig", CarSyncPlan.AICarFolder, schema, Pull()).Should().Be(CarSyncFamilies.AI);
            CarSyncPlan.FamilyOf("guid2", "FreeRide.FreeRideMissionConfig", CarSyncPlan.FreeRideFolder, schema, Pull()).Should().Be(CarSyncFamilies.AI);
            CarSyncPlan.TitleOf(CarSyncFamilies.AI).Should().Be("AI Car Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.AI).Should().Be("AI car");
            CarSyncPlan.MissingFolder(CarSyncFamilies.AI, new[] { CarSyncPlan.AICarFolder, CarSyncPlan.AIRoleFolder }).Should().Be(CarSyncPlan.DriveFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.AI, new[] { "Assets/Common" }).Should().BeNull();
            CarSyncPlan.FamilyOf("guid3", "CollisionDamageConfig", CarSyncPlan.DamageFolder + "/Resources", new CarSyncSchema { Types = new List<CarSyncType> { new CarSyncType { Type = "CollisionDamageConfig", Family = CarSyncFamilies.Effects } } }, Pull()).Should().Be(CarSyncFamilies.Effects);
            CarSyncPlan.TitleOf(CarSyncFamilies.Effects).Should().Be("Effects Sync");
            CarSyncPlan.TitleOf(CarSyncFamilies.UI).Should().Be("UI Sync");
            CarSyncPlan.TitleOf(CarSyncFamilies.Core).Should().Be("Core Sync");
            CarSyncPlan.NounOf(CarSyncFamilies.Core).Should().Be("game settings card");
            CarSyncPlan.MissingFolder(CarSyncFamilies.Core, new[] { "Assets/Common/Config", "Assets/Modules/World" }).Should().Be(CarSyncPlan.FollowCameraFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Core, new[] { "Assets/Common/Config", "Assets/Modules", "Assets/Scripts/UI/References" }).Should().BeNull();
            CarSyncPlan.CoreFolders.Should().HaveCount(11);
            CarSyncPlan.NounOf(CarSyncFamilies.UI).Should().Be("UI card");
            CarSyncPlan.MissingFolder(CarSyncFamilies.UI, new[] { CarSyncPlan.UIFolder, CarSyncPlan.MapIconFolder }).Should().Be(CarSyncPlan.UICardFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.UI, new[] { "Assets/Common/Config", "Assets/UI" }).Should().BeNull();
            CarSyncPlan.MissingFolder(CarSyncFamilies.Effects, new[] { CarSyncPlan.EffectsFolder }).Should().Be(CarSyncPlan.AudioFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Effects, new[] { "Assets/Common/Settings", "Assets/Common/Config" }).Should().BeNull();
            CarSyncPlan.MissingFolder(CarSyncFamilies.Car, new[] { "Assets/Common/Config/Vehicle Card" }).Should().Be(CarSyncPlan.CameraFolder);
            CarSyncPlan.MissingFolder(CarSyncFamilies.Helicopter, new[] { "Assets/Common/Config" }).Should().BeNull();
        }

        [Fact]
        public void SkippedFoldersMatchANameOrAPath()
        {
            var skip = new[] { "Test", "Assets/Common/Config/Freeride/Test flock mission" };

            AssetPaths.IsSkipped("Assets/Common/Config/Freeride/Test flock mission/VehicleConfig_A.asset", skip).Should().BeTrue();
            AssetPaths.IsSkipped("Assets/Common/Config/Mission/Test/MissionCard.asset", skip).Should().BeTrue();
            AssetPaths.IsSkipped("Assets/Common/Config/Freeride/FreeRideMissionConfig.asset", skip).Should().BeFalse();
            AssetPaths.IsSkipped("Assets/Common/Config/Tester Access/Tester.asset", skip).Should().BeFalse();
            AssetPaths.IsSkipped("Assets/Test.asset", skip).Should().BeFalse();
            AssetPaths.IsSkipped("Assets/Common/Config/Freeride/Test flock mission 2/A.asset", skip).Should().BeFalse();
            AssetPaths.IsSkipped("Assets/A/Test/B.asset", null).Should().BeFalse();
            var names = new[] { "Test", "MissionTest*" };
            AssetPaths.IsSkipped("Assets/Common/Config/UI Toolkit/MissionTestGameHudConfig.asset", names).Should().BeTrue();
            AssetPaths.IsSkipped("Assets/Common/Config/UI Toolkit/GameHudConfig.asset", names).Should().BeFalse();
            AssetPaths.IsSkipped("Assets/MissionTest/GameHudConfig.asset", names).Should().BeFalse();
            AssetPaths.IsSkipped("MissionTestA.asset", names).Should().BeTrue();
            AssetPaths.IsSkipped("Assets/A.asset", new[] { "*" }).Should().BeFalse();
        }

        [Fact]
        public void AFamilyFilterKeepsOnlyItsItemsDeletesAndConflicts()
        {
            var heli = CarSyncPlan.ForFamily(Pull(), Schema(), CarSyncFamilies.Helicopter);
            heli.Items.Select(i => i.AssetId).Should().Equal("AS-350", "part-h");
            heli.Deletes.Select(d => d.AssetId).Should().Equal("old-h");
            heli.Conflicts.Select(c => c.Id).Should().Equal(9L);
            var cars = CarSyncPlan.ForFamily(Pull(), Schema(), CarSyncFamilies.Car);
            cars.Items.Select(i => i.AssetId).Should().Equal("Hilux", "part-c");
            cars.Deletes.Should().BeEmpty();
            cars.Conflicts.Select(c => c.Id).Should().Equal(10L);
            CarSyncPlan.ForFamily(Pull(), Schema(), CarSyncFamilies.All).Items.Should().HaveCount(4);
        }

        [Fact]
        public void PushInTheHelicopterViewSendsOnlyHelicopterCards()
        {
            var schema = Schema();
            var all = Pull();
            var locals = new[]
            {
                new CarSyncLocal("AS-350", "g1", "GameData.HelicopterCard", "Assets/Common/Config/Helicopter/Cards", "HelicopterCard_AS-350", new JObject { ["coin"] = 5 }, "x1"),
                new CarSyncLocal("H130", "g2", "GameData.HelicopterCard", "Assets/Common/Config/Helicopter/Cards", "HelicopterCard_H130", new JObject { ["coin"] = 6 }, "x2"),
                new CarSyncLocal("Cerato", "g3", "GameData.VehicleCard", "Assets/Common/Config/Vehicle Card", "VehicleCard_Cerato", new JObject { ["coin"] = 7 }, "x3"),
            }.Where(l => CarSyncPlan.InFamily(CarSyncFamilies.Helicopter, CarSyncPlan.FamilyOf(l.AssetId, l.Type, l.Folder, schema, all))).ToList();
            var plan = CarSyncPlan.PlanPush(locals, CarSyncPlan.ForFamily(all, schema, CarSyncFamilies.Helicopter), schema);
            plan.Push.Select(l => l.AssetId).Should().Equal("H130");
            plan.PullFirst.Select(l => l.AssetId).Should().Equal("AS-350");
        }

        [Fact]
        public void TheWindowTitleFollowsTheFamily()
        {
            CarSyncPlan.TitleOf(CarSyncFamilies.Car).Should().Be("Car Sync");
            CarSyncPlan.TitleOf(CarSyncFamilies.Helicopter).Should().Be("Helicopter Sync");
            CarSyncPlan.TitleOf(CarSyncFamilies.All).Should().Be("Garage Sync");
            CarSyncPlan.ConsolePath(CarSyncFamilies.Helicopter).Should().StartWith("Helicopter");
        }
    }
}
