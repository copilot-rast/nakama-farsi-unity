# Changelog

## 0.9.9 — 2026-12-15 (package `com.nakamafarsi.unity` 3.23.0-nf.16)

The player picks a portrait from the Avatar AssetCards; the choice is stored per account on the server, so a second phone and other players see it. Nothing was removed.

- `CurrentUser.AvatarId` is now filled from `account_me.avatarAssetId` (`null` when nothing is chosen). `AvatarUrl` is unchanged.
- `ProfileProvider.GetAvatar(onComplete)` over `pp_avatar_get`: `AvatarSelection` with `AvatarId`, `Status` (`none`, `active`, `retired`), `StoredAvatarId`, `UpdatedAt`; `HasAvatar`, `IsRetired`.
- `ProfileProvider.SetAvatar(avatarId, onComplete)` over `pp_avatar_set`: blank or `null` clears; repeating the same id answers `Changed = false`. `ClearAvatar(onComplete)` clears.
- `ProfileProvider.GetAvatars(userIds, onComplete)`: up to 100 players, `PublicAvatar[]`. `GetPublic` now reads `social_profile` and fills `PublicProfile.AvatarId`.
- Errors in `AvatarErrorCodes`: `AVATAR_INVALID_ID`, `AVATAR_NOT_FOUND`, `AVATAR_NOT_AVAILABLE`, `AVATAR_GUEST_NOT_ALLOWED`, `AVATAR_CHANGES_OFF`, `AVATAR_PUBLIC_OFF`, `AVATAR_INVALID_USER`, `AVATAR_TOO_MANY_IDS`; helpers `IsUnavailableAvatar`, `IsSessionExpired`.
- Tests `AvatarTests`, `AvatarLiveTests` (local server, `NF_IT_URL`, `NF_IT_AVATAR_ID`); the guide sample compiles in `UnityCheck/Guide/Section6Avatar.cs`.

## 0.9.8 — 2026-12-13 (package `com.nakamafarsi.unity` 3.23.0-nf.15)

Player settings (graphics quality, volumes, steering, helicopter controls, HUD and general switches) are stored per account on the server, so a second phone restores them. Nothing was removed.

- `SettingsProvider.Get(onComplete)` over `prefs_get`: `SettingsSnapshot` with `Revision` and `Settings` (`SettingsValues`, `null` with revision 0 when the account has no record yet; `Exists` tells them apart). A reply without the snapshot object fails with `INVALID_RESPONSE`.
- `SettingsProvider.Save(SettingsSaveRequest, onComplete)` over `prefs_save`: `ExpectedRevision` 0 creates the record only if it is absent and must carry all 12 fields (`SettingsChanges.Defaults()` for reset, `SettingsChanges.From(values)` for a full copy); later saves send only the changed fields. The answer is the full stored snapshot with the new revision. Unknown fields stored by newer clients are kept and readable in `SettingsValues.Extra`.
- Errors: `PREFS_REVISION_CONFLICT` (nothing changed; `SettingsProvider.Latest(error)` is the newest snapshot), validation codes with the key in `ApiError.Field` (`PREFS_INVALID_TYPE`, `PREFS_OUT_OF_RANGE`, `PREFS_INVALID_VALUE`, `PREFS_NULL_VALUE`, `PREFS_UNKNOWN_FIELD`, `PREFS_FIELD_MISSING`, …), `PREFS_SYNC_OFF`, `UNAUTHORIZED`, `NETWORK_ERROR`; `RetryAfterSeconds` is kept. Helpers `IsConflict`, `IsValidation`, `IsSessionExpired`, `IsSyncOff`, `IsRetryable`.
- Tests `SettingsTests`, `SettingsLiveTests` (local server, `NF_IT_URL`); the guide sample (section 15) compiles in `UnityCheck/Guide/Section15.cs`.

## 0.9.7 — 2026-12-08 (package `com.nakamafarsi.unity` 3.23.0-nf.14)

Helicopters are items in the server economy, like cars. Nothing was removed.

- `HelicopterProvider.List([helicopterKey], onComplete)` over `pp_heli_list`: every helicopter (`HelicopterView`) with owned, starter, equipped, coin price, unlock level, `CanUnlockEarly` and the gem `UnlockPrices`, the fitted paint, slots (`HelicopterSlot`: `Label` in Persian and English, level, max level, the installed part, the `Next` level with its price and `Requires`, all parts with `Parameters`) and the final stats (`speed`, `maneuver`, `bodyPower`, `antiBullet` with base, bonus and total).
- `HelicopterProvider.Adopt(entries, selected, onComplete)` over `pp_heli_adopt`: sends once what the phone already has (`HelicopterAdoptEntry`: helicopter id, level per slot, paint, extra part ids). The server grants inside the console's limits, answers `Granted`, `Skipped` with a reason (`NOT_FOR_SALE`, `LEVEL_TOO_LOW`, `VALUE_CAP`, `ITEM_NOT_FOUND`) and `AlreadyAdopted` on a second call; `TOO_MANY_HELICOPTERS`, `TOO_MANY_PARTS`, `HELICOPTERS_OFF` keep their code.
- Shortcuts over `InventoryProvider`: `Buy` (helicopter, upgrade level or paint), `UnlockWithGem` (`inventoryx_unlock`), `Select` (equip the helicopter), `Fit` (equip a level or paint), `ResetPaint` (unequip a paint to go back to the free default).
- `ItemTypes.Helicopter` / `HelicopterPart`, `ItemKinds.Helicopter` / `HelicopterPart`, `HelicopterSlots` (`helicopterspeed`, `helicoptermaneuver`, `helicopterbody`, `antibullet`, `colorbody`, with aliases), `HelicopterStats`, `HelicopterErrorCodes`, `InventoryErrorCodes.PartHelicopterNotOwned`.
- Tests `HelicopterTests`; the guide sample (section 14) compiles in `UnityCheck/Guide/Section14.cs`.

## 0.9.6 — 2026-12-07 (package `com.nakamafarsi.unity` 3.23.0-nf.13)

Content and collections (console «محتوا و کالکشن‌ها»), with in-game banners as one use case. Nothing was removed.

A content has a server id `contentId` (UUID), a unique admin-set `title` (`teaser_game_start`) and a display `label`. Each position in the game (`billboard_1`, the first splash, the main menu banner, `billboard_hemmat`) is a collection, shown in the console as «جایگاه‌ها»; a one-item slot like the game-start teaser is a collection with one item. Contents are shown as «محتواها».

- `ContentProvider.GetContent(contentId, [sizeClass], onComplete)`, `GetContentByTitle(title, [sizeClass], onComplete)`, `GetCollection(collectionId, onComplete)`, `GetCollectionItem(collectionId, [mode], onComplete)`, `PickFromCollection(collectionId, mode, onComplete)`, `GetAllCollections`, `ReportView`, `ReportViews`, `ReportClick`, `ReportViewByTitle`, `ReportClickByTitle`, `EnsureFile`, `PruneCache` (namespace `PolicePatrol.Sdk.Content`) over `client.Core.Media` (`NakamaFarsi.Sdk.Media.MediaClient`).
- Disk cache by sha256 under `persistentDataPath/NakamaMedia`; versions for collections, the collection list and contents; the cached contents go with every item call (`known`); local pick for `offline_allowed`, `CONTENT_OFFLINE` for `force_online` when the server cannot be reached.
- `BannerBillboard` (in the core package, `NakamaFarsi.Sdk.Unity.Media`) shows a collection item on a Renderer, SpriteRenderer, UI (through UnityEvents) or AudioSource, and plays video through `IBannerVideoPlayer`, so the game keeps its own player (`GlobalVideoPlayerService.PlayUrl`, `VideoFileResolver`, `InstituteQuizMediaPresenter`, `VideoStream`).
- Tests `MediaTests` (core) and `ContentProviderTests`.

## 0.9.5 — 2026-12-07 (package `com.nakamafarsi.unity` 3.23.0-nf.12)

Driving statistics from the game's own statistics system can now reach the server. Nothing was removed.

- New context keys `surface` (`road`, `offroad`), `dayPeriod` (`day`, `night`) and `weather` (`snow`, `rain`, `clear`): `PolicePatrolContextKeys.Surface`, `DayPeriod`, `Weather`; enums `DrivingSurface`, `DayPeriod`, `WeatherGroup` and their wire values in `PolicePatrolEnvironment`.
- `PolicePatrolEvents.SetSurface`, `SetDayPeriod`, `SetWeather`, `ClearEnvironment` set them on every following event, so any event can be broken down by them in the dashboard.
- Distance helpers that carry their own key on the event: `DistanceOn(surface, km)`, `DistanceOnRoad`, `DistanceOffroad` (`Vehicle:DistanceSurface`, stat `distance_surface_km`), `DistanceAt(period, km)`, `DistanceAtDay`, `DistanceAtNight` (`Vehicle:DistanceDayPeriod`, stat `distance_day_period_km`), `DistanceIn(weather, km)`, `DistanceInSnow`, `DistanceInRain`, `DistanceInClear` (`Vehicle:DistanceWeather`, stat `distance_weather_km`). Each is a share of `Distance`, never added to it.
- Collision helpers: `Collision` (`Vehicle:Collision`, stat `collisions`), `CarCollision` (`Player:CarCollision`, `car_collisions`), `TrafficCollision` (`Player:TrafficCollision`, `traffic_collisions`), `CarDestroyedByCollision` (`Player:CarDestroyed`, `cars_destroyed_by_collision`) and `CollisionWith(withCar, withTrafficCar)` for one collision as the game reports it.
- Test `DrivingEnvironmentAndCollisionHelpersSendTheirOwnContext`.

## 0.9.4 — 2026-12-06 (package `com.nakamafarsi.unity` 3.23.0-nf.11)

Addressables references in Asset Sync, and an address list in every content pack. This version also carries every "Unreleased" section below. Nothing was removed.

- Asset Sync, Car Sync and every family window send Addressables reference fields (any `AssetReference` subclass) as `{"address", "guid", "type"}`. `address` comes from the Addressables settings (empty when the file is not Addressable), `type` is the `T` of `AssetReferenceT<T>` (`AudioClip`, `Texture2D`). An empty reference is `null`.
- The scan warns, in Asset Sync and in the family window, for every reference whose file is not Addressable, like the shop card scanner does.
- Pull sets `m_AssetGUID` from `guid`. When `address` is set and an Addressables entry has it, that entry's GUID wins, so a missing or stale GUID is fixed from the address. An address that no entry has keeps the GUID and adds a warning. A new GUID clears the sub-object name.
- Old payloads still apply: `{"m_AssetGUID": …}` (the shape older versions sent for these fields) and `null`.
- The game's own `PolicePatrolAssets.LoadAndApply` reads the same shape and uses the GUID.
- Content Publish writes `addresses.json` at the root of every pack: `{version, items:[{address, guid, type, labels, assetPath, size, preview}]}` for every entry of the groups that build to the remote path. With "Previews for the panel" on (the default), copies of `.mp3 .ogg .wav .png .jpg .jpeg` files go to `preview/<guid>.<ext>`. The catalog does not list these files, so the game never downloads them. The result line shows the address count.
- New `AddressableReferenceConverter` (runtime), `AddressableLookup` and `AddressableLookupResolver` (editor), `ContentBuilder.WriteAddressList`, `AssetScanResult.AddressWarnings`. Tests `AddressableReferenceTests`.
- Needs a server from 2026-12-06 (pp `nakama` branch) to keep the address list; older servers store `addresses.json` and the previews as plain files.

## Unreleased (AI car cameras)

The settings and cameras of the AI cars now sync with AI Car Sync. Nothing was removed.

- `VehicleSettings` in `Assets/Common/Config/Vehicle Setting/Enemy`, `Traffic` and `Backup`, and the `VehicleCameraSettings` they link, are the `ai` family when only AI cars use them. The console edits the camera on the AI car's Camera tab.
- Car Sync no longer pushes or pulls them; settings or cameras that a player car also uses stay with Car Sync.
- AI Car Sync now asks for `Assets/Common/Config/Vehicle Setting` and `Assets/Common/Config/Camera Settings`.
- New `CarSyncPlan.VehicleSettingFolder`, `AISettingFolders`. Test `AIVehicleSettingsAndTheirCamerasBelongToAICarSync`.

## Unreleased (game settings)

The one-of-a-kind game configs move into the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Core Sync. The toolbar adds Game settings.
- `GameDatabaseCard`, `StatisticsDesign`, `TesterDeviceConfig`, `PointConfig` (world streaming), `BackupConfig`, `FollowStateData`, `GeneralCutSceneCatalog`, `GarageCard`, `GalleryShopBridgeConfig`, `GunGalleryConfig` and `InstituteQuizCatalog` are the `core` family, edited under Game assets > Game settings.
- They live in 11 folders, listed in `CarSyncPlan.CoreFolders`; the window offers to add a missing one. The `GarageCard` consumption gradient is kept as it is but cannot be edited in the console.
- New `CarSyncFamilies.Core`, `CarSyncPlan.CoreFolders`, `StreamingFolder`, `FollowCameraFolder`, `ShopBridgeFolder`, `GunGalleryFolder`.

## Unreleased (user interface)

The game's UI Toolkit configs move into the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > UI Sync. The toolbar adds UI.
- `GameHudCard`, `GeneralPopupConfig`, `PauseMenuConfig`, `MissionResultConfig`, `StatisticsConfig`, `WorldHealthBarsConfig`, `GarageReferenceConfig`, `GarageInspectCameraConfig`, `GarageCategoryCameraConfig`, `GarageVehiclePreviewConfig`, `GarageSceneSessionConfig`, `MapReferenceConfig`, `MapPageCard`, `MapItemIconManagerConfig` and `MapItemIconPreset` are the `ui` family, edited under Game assets > User interface.
- The cards live in `Assets/Common/Config/UI Toolkit`, `Assets/Common/Config/MapIconPreset` and `Assets/UI/Cards`; the window offers to add a missing folder.
- Skipped folders accept a file name prefix that ends with `*`. The default list now has `MissionTest*`, so the `MissionTest...` configs next to the real ones are never pushed. Existing projects get it added once on the next load; remove it in Asset Sync if you want them back.
- New `CarSyncFamilies.UI`, `CarSyncPlan.UIFolder`, `MapIconFolder`, `UICardFolder`, `AssetSyncSettings.SkipDefaults`.

## Unreleased (effects and sound)

Effects, effect sounds, game music, crash damage and crash stability in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Effects Sync. The toolbar adds Effects.
- `EffectConfig`, `EffectAudioConfig`, `ScrapeEffectConfigSO`, `CollisionEffectConfigSO`, `VehicleDamageEffectConfigSO`, `GameMusicConfig`, `CollisionDamageConfig` and `VehicleStabilityConfig` are the `effects` family, edited under Game assets > Effects and sound.
- The cards live in `Assets/Common/Settings/Effects`, `Assets/Common/Config/Audio` and `Assets/Common/Config/DamageFactors`; the window offers to add a missing folder.
- New `CarSyncFamilies.Effects`, `CarSyncPlan.EffectsFolder`, `AudioFolder`, `DamageFolder`.

## Unreleased (gun look, sound, shooting and aiming)

Weapon Sync now also carries the gun look and sound cards, the shooting behaviours and the aim configs. Nothing was removed.

- `GunVisualConfig` and `GunAudioConfig` are linked from a `GunConfig` and edited on the weapon's Look and Sound tabs in the console.
- `AIShootingBehaviour`, `AutoShootingBehaviour`, `ManualShootingBehaviour`, `AiAimConfig`, `AutoAimConfig` and `ManualAimConfig` are edited under Weapon > Shooting and aiming. An AI role's shooting behaviour is now a card link.
- Weapon Sync asks for `Assets/Common/Config/GunVisual`, `GunSFX`, `GunAiming`, `Assets/Common/Settings/Gun Settings` and `Assets/Modules/GamePlay/Shooting/Aiming`; the window offers to add a missing folder.
- The old `MissAiming` range inside the two AI shooting behaviour files is kept as it is. Unity reads it as the default until the file is saved again.
- New `CarSyncPlan.GunLookFolder`, `GunSoundFolder`, `GunAimingFolder`, `GunSettingsFolder`, `AimConfigFolder`.

## Unreleased (AI cars and free ride)

AI cars, their roles, drive settings and free ride in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > AI Car Sync. The toolbar adds AI cars.
- `VehicleAI.VehicleConfig`, `VehicleAI.Cards.VehicleAIConfig`, `AISettingsSO`, `FreeRide.FreeRideMissionConfig` and `FreeRide.FreeRideMissionRepository` are the `ai` family. Speed, body, mission behaviour, getaway, role, roads, spawn and path, drive tuning curves, free ride offers and levels are edited in the console.
- Crew `CharacterCard`s and the map icon preset stay Unity file links.
- `MissionEntitySettingsCard.Targets` is edited in the console; a target of type VehicleConfig links an AI car.
- The cards live in `Assets/Common/Config/Vehicle Config`, `Vehicle AI Config`, `Assets/Common/Settings/Driving Setting` and `Assets/Common/Config/Freeride`; the window offers to add a missing folder.
- New Asset Sync setting "Folders to skip" (`SkippedFolders`, default `Test` and `Test flock mission`): a plain name skips every folder with that name, a path skips only that folder. Test cards are never pushed.
- Camera settings (`Vehicles.Config.VehicleCameraSettings`, linked from a car's or helicopter's settings) are edited in the console on the car and helicopter Camera tab. They sync with the car family and live in `Assets/Common/Config/Camera Settings`, which Car and Helicopter Sync now ask for.
- New `CarSyncFamilies.AI`, `CarSyncPlan.AICarFolder`, `AIRoleFolder`, `DriveFolder`, `FreeRideFolder`, `AssetPaths.IsSkipped`. Tests `AICardsAreTheirOwnFamilyAndNeedTheirFolders`, `SkippedFoldersMatchANameOrAPath`.

## Unreleased (weather, traffic and cutscenes)

Weather, traffic and cutscene cards in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Environment Sync. The toolbar now picks All, Cars, Helicopters, Weapons, Story, POI, Dialogues or Environment.
- `WeatherConfigCard`, `Missions.TrafficCard`, `Missions.CutSceneCard` and `Missions.CutSceneLiveConfig` are the `environment` family (the server schema says so). Season, time, weather, light and fog colours, traffic density and cutscene timing are edited in the console. Colours travel as Unity `r g b a` numbers.
- Cutscene prefabs and `[SerializeReference]` lists stay in Unity; the applier already skips them and keeps fields missing from the JSON.
- `MissionCard.Traffic`, `MissionCard.weather` and `MissionCard.CutScenes` are now card links in the console.
- The cards live in `Assets/Common/Config/Weather Card`, `Traffic Card` and `CutScene Card`. When one is not an Asset Sync folder, the window says so and has a button that adds it.
- The weather table (`WeatherCard`, Resources/WeatherConfig) and `WeatherEffectCard` are in the same family and folder: the console edits the season × time cells, shares and looks; effect prefabs stay in Unity.
- New `CarSyncFamilies.Environment`, `CarSyncPlan.WeatherFolder`, `TrafficFolder`, `CutSceneFolder`. Test `EnvironmentCardsAreTheirOwnFamilyAndNeedTheirFolders`.

## Unreleased (dialogues)

Mission dialogues in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Dialogue Sync. The toolbar now picks All, Cars, Helicopters, Weapons, Story, POI or Dialogues.
- `Missions.MissionDialogueCard` is the `dialogue` family (the server schema says so). Lines (speaker, text, order, duration), type, timing, trigger point, repeat, POI type and weather are edited in the console. Audio clips and pictures stay Unity references: the console shows their names and keeps them as they are.
- `MissionCard.Dialogues` is now a list of dialogue cards in the console; a mission may still hold a Unity reference the server resolves by guid.
- Dialogue cards live in `Assets/Common/Config/Dialogue Card`. When that folder is not an Asset Sync folder, the window says so and has a button that adds it.
- New `CarSyncFamilies.Dialogue`, `CarSyncPlan.DialogueFolder`. Test `DialogueCardsAreTheirOwnFamilyAndNeedTheDialogueFolder`.

## Unreleased (points of interest)

Points of interest in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > POI Sync. The toolbar now picks All, Cars, Helicopters, Weapons, Story or POI.
- `POIs.POICard` is the `poi` family (the server schema says so). Its identity card and treasure cards (`AssetData.Cards.AssetCard`) belong to it too: the server pull says so, and before the first push any card under `Assets/Common/Config/POI` counts as POI. Scene ids, discovery, chapter and treasures are edited in the console; fields the console does not know pass through unchanged.
- When `Assets/Common/Config/POI` is not an Asset Sync folder, the window says so and has a button that adds it.
- New `CarSyncFamilies.POI`, `CarSyncPlan.POIFolder`. Test `POICardsAndTheirIdentityCardsAreThePOIFamilyAndNeedThePOIFolder`.

## Unreleased (story)

Chapters, levels and missions in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Story Sync. The toolbar now picks All, Cars, Helicopters, Weapons or Story.
- `Chapters.ChapterCard`, `Levels.LevelCard`, `Missions.MissionCard`, `Missions.MissionVehicleSettingsCard` and `Missions.MissionHelicopterSettingsCard` are the `story` family (the server schema says so). Rewards, star rules, mission modes and alarms are edited in the console and pulled like any other field; fields the console does not know (`levelObjects`, `MissionObjects`, `Targets`) pass through unchanged.
- Story cards live in `Assets/Common/Config/Chapter Card` and `Assets/Common/Config/Mission`. When one of them is not an Asset Sync folder, the window says so and has a button that adds it.
- New `CarSyncFamilies.Story`, `CarSyncPlan.ChapterFolder`, `MissionFolder`, `NounOf`; `MissingFolder` now checks every folder a family needs. Test `StoryCardsAreTheirOwnFamilyAndNeedTheChapterAndMissionFolders`.

## Unreleased (weapons)

Weapons in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Weapon Sync. The toolbar now picks All, Cars, Helicopters or Weapons.
- `GameData.GunCard` and its `GunConfig` are the `weapon` family (the server schema says so). The upgrade ladders (`steps` of each stat) are edited in the console and pulled like any other field.
- Weapon cards live in `Assets/Modules/GameData/Guns/Data`. When that folder is not an Asset Sync folder, the window says so and has a button that adds it.
- A weapon made in the console stays off on the server until a push from Unity sends its `config.Visual`.
- New `CarSyncFamilies.Weapon`, `CarSyncPlan.WeaponFolder`, `CarSyncPlan.MissingFolder`; test `WeaponCardsAreTheirOwnFamilyAndNeedTheGunsFolder`.

## Unreleased (branch `heli-sync`)

Helicopters in the same garage sync. Nothing was removed.

- New menu Tools > PolicePatrol > Helicopter Sync. Car Sync and Helicopter Sync open the same window; a toolbar picks All, Cars or Helicopters, and Check, Pull and Push only touch that family.
- The family of a card comes from the server pull (`families`), then the schema type (`family`), then the folder (`Helicopter_<id>` / `Vehicle_<id>`). New `CarSyncFamilies`, `CarSyncPlan.FamilyOf`, `InFamily`, `ForFamily`, `TitleOf`, `ConsolePath`.
- A helicopter made in the console stays off on the server until a push from Unity sends its `settings.visualPrefab`.
- Tests `CarSyncFamilyTests`, and `CarSyncServerTests.HelicopterCardsCarryTheirFamilyThroughPushAndPull` against a live server.

## Unreleased (branch `cars-sync`)

New editor window Tools > PolicePatrol > Car Sync for the console car editor (server `/v2/pp/garage/editor`). Nothing else changed.

- Check server reads the garage schema, the pending pull, open conflicts and the Unity hash of every car card, and scans the Asset Sync folders.
- Pull writes only the fields the console changed (`fields`), skips fields with an open conflict (`hold`) and fields owned by Unity, creates console-made cards (id-less cards get the server id as their GUID), deletes cards deleted in the console after a confirm, then acks each card with the data now in Unity.
- Push sends car cards whose canonical hash differs from the server's Unity hash; cards with newer server data wait for a pull. The result lists conflicts (pick the winner in the console) and console-owned fields the server kept.
- Pure logic in `CarSyncPlan` (owners with parent fallback, field merge, push plan, meta GUID patch), tests `CarSyncTests`, and `CarSyncServerTests` against a live server when `PP_GARAGE_IT_URL` and `PP_GARAGE_IT_API_KEY` are set.

## 0.9.3 — 2026-11-25 (package `com.nakamafarsi.unity` 3.23.0-nf.9)

- `PaymentPoller.IsRetryable` stops at once on `STORE_CONFIGURATION_REJECTED`, `METHOD_UNAVAILABLE` (new `PaymentErrorCodes.MethodUnavailable`) and `STORE_MODE_CHANGED`, also when the server still answers 503; `STORE_UNAVAILABLE` stays retryable.

## 0.9.2 — 2026-11-25 (package `com.nakamafarsi.unity` 3.23.0-nf.8)

The server fills the stage and the car of every analytics event during a stage. Nothing was removed and every call keeps working.

- During a stage the game does not need `PolicePatrolEvents.SetMission` or `SetVehicle`: the server takes `stage`, `attemptId`, `vehicle` (Unity id such as `Tiggo8`) and `vehicleClass` from the attempt that `StageProvider.Start` opened (the car sent with the start, or the equipped car when the start named none), at the time of each event (`time` is set by the SDK). Old builds that still set them keep working; a value that differs from the server is replaced and the event is flagged on the server (admin settings).
- New `PolicePatrolEvents.SetMode(mode)` (only `mode`, story or freeride) and `PolicePatrolEvents.ClearVehicle()`. Use `SetVehicle` only outside a stage, for example in the garage.
- `insights_send` events (`NakamaFarsiRpcs`) need no `mission` or `car` tag during a stage either; the server fills them with the stage key and the car key (such as `tiggo8`).
- Guide sample `Sections10To12.Snippet0` sets only the gun and the mode (`SetMission(mode)`, which also works on 0.9.0); `Snippet0Garage` sets the car outside a stage and clears it with `SetVehicle(null, null)`. Test `DuringAStageTheGameSendsNoCarOrStage`.

## 0.9.0 — 2026-11-23 (package `com.nakamafarsi.unity` 3.23.0-nf.6)

Typed APIs for two Police Patrol server features: server data that requires a connection, and car condition with services. Every 0.8 call and model keeps working (the `com.policepatrol.sdk` 0.5.21 API is unchanged); new fields are init properties on the same records.

- Online requirement for server data: `AssetProvider.LoadManifest(folder, recursive, [etag,] onComplete)` answers an `AssetManifest` (`Items`, `Etag`, `Client`, `ServerTime`, `NotModified`, `Count`); `AssetClientPolicy` (`RequireOnline`, `MaxCacheAgeHours`, `MaxCacheAge`; `None` when the server sends no `client`). `AssetProvider.Manifest` keeps its signature.
- After a successful manifest the loader saves the policy, and after a successful load the UTC load time, in the cache: new optional interface `IAssetCacheMeta` (`LoadState`, `SaveState`) with `AssetCacheState` (`Policy`, `LoadedAt`, `ServerTime`), implemented by `FileAssetCache` and `MemoryAssetCache`. Own `IAssetCache` implementations still compile; without `IAssetCacheMeta` they keep the old offline behaviour (unless the SDK overrides below are set).
- When the manifest call fails with a network error or a 5xx: if the saved policy (or the override) requires online, `LoadFolder` / `PolicePatrolAssets.LoadAndApply` fail with `AssetErrorCodes.OnlineRequired` (`ASSETS_ONLINE_REQUIRED`); if a max cache age is set and the last online load is older (or unknown), they fail with `AssetErrorCodes.CacheTooOld` (`ASSETS_CACHE_TOO_OLD`, meta `ageHours`, `maxCacheAgeHours`, `loadedAt`). Both keep the original status and have meta `originalCode`, `originalStatus`, `folder`. Otherwise the cache is used as before. 4xx answers fail as before.
- Overrides: `AssetProvider.RequireOnline` / `MaxCacheAge` and the same on `PolicePatrolAssets` (`bool?` / `TimeSpan?`, null = follow the server). `PolicePatrolAssets.LastLoad(folder)`. `AssetFolder.Policy` and `AssetFolder.LoadedAt`.
- Cars (`PolicePatrol.Sdk.Cars`): `CarProvider.Condition(onComplete)` and `Condition(vehicleKey, route, [noQuotes,] onComplete)` (`pp_car_condition`) answer `CarConditions` (`ServerTime`, `Route`, `Adopted`, `Cars`, `Equipped`, `Find`, `ReceivedAt`, `ServerOffset`, `ServerNowAt`). `CarView`: `VehicleKey` (Unity id), `ServerKey`, `GameId`, `ItemId`, `Equipped`, `Condition` (`CarCondition`, 0..100), `Critical`, `NeedsCriticalService`, `InService`, `Repairing`, `CanDrive`, `ParkedPoi`, `Services`, `Quotes` (`CarQuote` with `CarPrice`), `UpdatedAt`, `Percent`, `Quote`, `Running`, `IsCritical`.
- `CarProvider.StartService(vehicleKey, slot, route, onComplete, requestId = null)` (`pp_service_start`) and `FinishService(vehicleKey, slot, skip, onComplete, requestId = null)` (`pp_service_finish`) answer `CarServiceResult` (`Replayed`, `AlreadyDone`, `Completed`, `Charged`, `Service`, `Car`). Without a request id the SDK reuses one id for retries of the same action until it succeeds or fails for good (`CarProvider.IsRetryable`), like `InventoryProvider.Buy`.
- `CarService` (`ServiceId`, `Slot`, `State`, `Route`, `StartedAt`, `EndsAt`, `Seconds`, `SecondsLeft`, `Gem`, `GemToFinish`, `Charged`, `SkipGem`, `Source`, `FinishedAt`, `FinishedBy`) counts down from the moment the answer arrived, not from the device clock: `SecondsLeftAt(localNow)`, `SecondsLeftNow`, `LocalEndsAt`, `IsReadyAt`, `Progress`, `ServerOffset`.
- `CarProvider.Report(vehicleKey, CarConditionReport, [parkedPoi,] onComplete)` (`pp_car_report`, the server only takes lower values) answers `CarReportResult`. `CarProvider.Adopt(IEnumerable<CarAdoptEntry>, onComplete)` (`pp_car_adopt`, once per player; `CarAdoptTicket.From(slot, startedAtUtc, seconds, gem)` sends .NET ticks) answers `CarAdoptResult` (`Adopted`, `AlreadyAdopted`, `Mode`, `TicketsTrusted`, `Applied`, `Skipped`, `IgnoredServices`, `Cars`).
- Constants: `CarSlots` (`fuel`, `tire`, `oil`, `brake`, `carWash`, `health`, `repair`; `All`, `FromIndex`, `ToIndex`, `Of(enum)`, `ToEnum<T>`, `Normalize`; index order Fuel, Tire, Oil, Brake, CarWash, Health), `CarRoutes`, `CarServiceStates`, `CarErrorCodes` (`SERVICE_ALREADY_RUNNING`, `SERVICE_NOT_READY`, `SERVICE_NOT_RUNNING`, `SERVICE_NOT_NEEDED`, `SERVICE_NOT_AVAILABLE`, `SERVICE_SLOT_INVALID`, `SERVICE_ROUTE_INVALID`, `CAR_NEEDS_SERVICE`, `CAR_IN_SERVICE`, `CAR_CONDITION_OFF`, `CAR_REPORTS_OFF`, `CONDITION_INVALID`, `VEHICLE_KEY_REQUIRED`, `TOO_MANY_CARS`, `INSUFFICIENT_BALANCE`, `ITEM_NOT_OWNED`, `ITEM_NOT_FOUND`, `REQUEST_ID_REUSED`, `REQUEST_ID_REQUIRED`, `INVALID_POI`). Car calls keep the server codes as they are.
- Stages: `StageResult.CarWear` (`CarWear`: `VehicleKey`, `Applied`, `Replayed`, `Before`, `After`, `Wear`, `WearOf`, `NeedsCriticalService`, `Critical`) from `extensions.pp_car`. `CarWearFields` (`distanceKm`, `offroadKm`, `brakeKm`, `vehicleCondition`, `Build`, `Add`) for the `fields` of `StageProvider.Complete`. `StageErrorCodes.CarNeedsService` (`CAR_NEEDS_SERVICE`, meta `vehicleKey`, `slots`) and `CarInService` (`CAR_IN_SERVICE`, meta `slot`, `endsAt`, `secondsLeft`) from `StageProvider.Start` when the server car gate is on; other stage codes are unchanged.

## 0.8.0 — 2026-11-23 (package `com.nakamafarsi.unity` 3.23.0-nf.5)

Backup units from the server (Police Patrol server `nakama` @ d9c3469d1). Nothing in 0.7 changed.

- `BackupProvider.List(onComplete)` and `List(attemptId, mission, onComplete)` (`pp_backup_list`) answer a `BackupList`: `Units` (`BackupUnit`: `Key`, `Kind`, `Title`, `Icon`, `Count`, `UnityIds`, `Sort`, `CallsPerMission`, `SecondsBetweenCalls`, `Used`, `CallsLeft`, `NextCallAt`, `SecondsUntilNextCall`, `IsGround`, `IsAir`, `Serves(unityId)`), `Enabled`, `Unlimited`, `DebitOn`, `DebitOnArrival`, `RefundSeconds`, `RequireRun`, `EnforceCap`, `CallsPerMission`, `EnforceCooldown`, `SecondsBetweenCalls`, `CarsOutAtOnce`, `LimitsPer`, `ServerTime`, `Find(key)`, `OfKind(kind)`, `For(kind, unityId)`, `CanCall(unit)`.
- `BackupProvider.Use(key, attemptId, requestId, onComplete)` and `Use(key, attemptId, requestId, unitId, mission, onComplete)` (`pp_backup_use`, idempotent by `requestId`; an empty one gets `NewRequestId()`) answer the list with `Use` (`BackupUse`: `RequestId`, `Key`, `Kind`, `AttemptId`, `Mission`, `UnitId`, `Debited`, `Status`, `At`, `Replayed`, `Refunded`).
- `BackupProvider.Refund(requestId, onComplete)` (`pp_backup_refund`, only when the panel takes a unit at the call).
- Constants `BackupKinds` (`Ground`, `Air`), `BackupDebitModes` (`Arrival`, `Call`), `BackupErrorCodes` (`NotOwned`, `Limit`, `Cooldown`, `NotFound`, `UnitNotAllowed`, `StageNotRunning`, `RefundOff`, `RefundExpired`, `UseNotFound`, `RequestIdReused`). Server codes come back unchanged; `BACKUP_COOLDOWN` fills `ApiError.RetryAfterSeconds`.

## 0.7.0 — 2026-11-22 (package `com.nakamafarsi.unity` 3.23.0-nf.3)

Typed APIs for the levels, stats and cars server features (Police Patrol server `nakama` @ e12ac90cc). Every 0.6 call and model keeps working; new fields are init properties on the same records.

- Stages: `PlayerStage.Settings` (`StageSettings`: `UnityLevelId`, `Context`, `Brief`, `Message`, `ResultRoute`, `ShowExperiencePanel`, `ShowRewardPanel`, `StartPoint`, `Missions` with `StageMission` / `StageTarget` / `StageEnemy`, `Raw`, `Get<T>`), `StarRules` (`StarRule`, `StageCondition`), `StarTemplate`, `MinSeconds`, `NoReplayAfterWin`, `Replayable`, `CanStart`, `Description`, `IconUrl`, `Address`, `Metadata`, `Locks`, `Wins`, `BestSeconds`, `Claimed`, `ClaimedXp`, `StarMultipliers`, `RewardsLeft`, `ChapterKey`, `UnityLevelId`, `Context`.
- Chapters: `PlayerChapter.Settings` (`ChapterSettings`: `Poi`, `PoiCard`, `StartMode`, `TriggerRadius`, `ProgressionMode`, `Locator`), `Kind`, `IsPoi`, `IsFreeRide`, `FreeRideOffers` (`FreeRideOfferSettings`, read from the `freeride` chapter settings, code defaults when a field is missing), `Description`, `IconUrl`, `Address`, `Metadata`, `Locks`, `Stars`, `MaxStars`. `PlayerMilestone.Id`, `Reached`, `PrizeKey`, `PrizeGroupKey`. `PlayerProgress.MaxStars`, `ServerTime`, `FreeRideChapter`, `FreeRideOffers`, `FindStage`, `FindByUnityLevel(unityLevelId, context)`, `PoiChapters(poi)`. Constants `StageFields`, `StageContexts`, `StarTemplates`, `ChapterKinds`.
- Stage result: `StageResult.Criteria` (`StageCriterion`: `Field`, `Value`, `Stars`), `MilestoneIds`, `TimeSavedPercent`, `MinSeconds`, `Replayable`, `StarRules`, `PreviousBestStars`, `ChapterKey`, `ServerSeconds`, `Unlocks` (typed trophy steps the result unlocked).
- `StageProvider.Start(stageKey, vehicleKey, onComplete)` sends the car (`vehicleKey` and `itemKey`, Unity id or item key); `StageAttempt.Item` (`StageItem`) and `StageAttempt.TimeLimitSeconds`.
- Stage errors with the `PROGRESS_` prefix: `StageErrorCodes.AlreadyWon` (`STAGE_ALREADY_WON`), `ItemRequired` (`STAGE_ITEM_REQUIRED`), `ItemNotAllowed` (`STAGE_ITEM_NOT_ALLOWED`), `ItemNotOwned` (`ITEM_NOT_OWNED`). `STAGE_ALREADY_WON` used to come back unchanged; `ApiError.ServerCode` still has the server code.
- Trophies: `StatsProvider.Trophies(group?)` answers a `TrophyPage` (`Groups` → `TrophyGroup` → `TrophyInfo` → `TrophyStep` with `Progress`, `Available`, `Claimable`, `ClaimStatus`, `Rewards` (`TrophyReward`), `Conditions` (`TrophyCondition` with `Tag`, `TagKey`, `TagValue`, `IsAnyTag`, `Current`, `Target`, `Met`)), `Totals`, `Unlocked`. `StatsProvider.Claim(trophyKey, step)` and `ClaimStep(stepId)` answer a `TrophyClaim`. Constants `TrophyGroups`, `TrophyClaimModes`, `TrophyClaimStatuses`; codes `StatsErrorCodes.AlreadyClaimed`, `NothingToClaim`, `StepLocked`, `StepNotFound`, `GroupNotFound`, `ClaimBusy`, `TooManyKeys`.
- Trophy notifications: the socket notification 1501 (`trophy_step`) raises `StatsProvider.TrophyStepUnlocked` with a `TrophyUnlock` (on the main thread). `TrophyUnlock.FromNotification`, `StatsProvider.TrophyNotificationCode` (set from `analytics_config`).
- Stats: `StatsProvider.Mine(keys, onComplete)`; `PlayerStat.Period`, `SplitBy`, `Value`, `Current`, `Tags` (`StatTag`), `Tag(tag)`, `Tag(key, label)`, `TagsOf(key)`. `StatsConfig.Thresholds`, `BigJumpHeight`, `BigJumpLength`, `MmOvertakeGap`, `Threshold(key)`, `NotificationCode`, `ClaimMode`, `Day`, `Events`; `StatConfig.Period`, `SplitBy`. `StatReportRow.Tag`, `Current`; `StatsReport.Unlocks`, `Duplicate`. `StatsProvider.Goals` and `Mine()` answer as before.
- Design events: `PolicePatrolEvents` (`SetVehicle`, `SetGun`, `SetMission`, `Distance`, `DistanceForward`, `DistanceBackward`, `DistanceClean`, `CleanRun`, `DistanceTopSpeed`, `TopSpeed`, `Drift`, `ObstacleByCar`, `Turn180`, `Spin`, `Thread`, `RanOut`, `Arrest`, `Kill`, `ObstacleByGun`, `Shots`, `PlayTime`, `SecretPlace`, `HiddenPrize`, `Paint`, `Jump`, `Overtake`, `Design`), `PolicePatrolDesignIds`, `PolicePatrolContextKeys`, `RanOutKind`.
- Cars and parts: `InventoryProvider.Get(withProfile)` and `Get(type, withProfile)`; `PlayerItem.Kind`, `IsCar`, `IsPart`, `Profile`, `CarProfile` (`CarClass`, `GameId`, `Performance`, `Services`, `GarageMultiplier`, `Slots` → `CarSlot`, `DefaultParts`, `UnlockGem`), `PartProfile` (`CarKey`, `Slot`, `EquipSlot`, `Level`, `Parameters`, `ConstParameters`, `Tags`, `Requires`, `Sellable`), `Stats` (`CarStat`: `Base`, `Bonus`, `Total`), `Installed`, `Equipped`, `Metadata`, `Description`, `IconUrl`, `ImageUrl`. `PlayerInventory.Equipped`, `OwnedCount`, `TotalCount`, `Find`, `Cars`, `PartsOf`. Constants `ItemKinds`, `ItemTypes`.
- `InventoryProvider.Equip(itemKey)` and `Unequip(itemKey)` (`economy_item_equip` / `economy_item_unequip`) answer an `EquipChange` (`Item`, `Slot`, `Unequipped`). `InventoryErrorCodes.PartVehicleNotOwned` (`PART_VEHICLE_NOT_OWNED`, meta `vehicleKey`).
- Asset Sync: the push answer's `routing` part (`AssetSyncResult.Routing`, `AssetRouting`, `AssetRoutingRow`, `AssetRoutingActions`) is shown in the window after every push (which card went to which kind and item, pending, skipped, errors; "routing is off" when the server sent none). A "Dry run" toggle sends `dryRun: true` and saves nothing (`AssetSyncApi.SyncAsync(items, deletes, dryRun)`, `AssetSyncRunner.PushReportAsync`, `AssetPushReport`).
- Large answers over the socket: the socket now reads messages up to 4 MB (`NakamaFarsiOptions.SocketMaxMessageBytes`). Nakama's default of 256 KB made `economy_inventory` with `type: "part"` and `withProfile` (about 350 KB) wait 10 seconds and then go over HTTP.

## 0.6.1 — 2026-11-19 (package `com.nakamafarsi.unity` 3.23.0-nf.2, git `dev`)

- Samples: Police Patrol Quick Start logs `SDK_NOT_INITIALIZED` and stops when there is no SDK config, instead of a `NullReferenceException`.
- Poolakey installer (both layers): Unity 6 projects get the Unity 6 package, Unity 2020–2023 projects get the 2020_2023 package (`PoolakeyInstaller.PackageUrl`, `IsUnity6`).
- Ledger: item rows have `Unit` = the item key (Unity form) and `RefId` in Unity form; `LedgerProvider.List(..., refId)` sends `refId` to the server, so paging works with the filter (needs the server from this release: older servers refuse the field).
- Inventory: an owned item whose sale was stopped in the panel stays in `InventoryProvider.Get` with `PlayerItem.SaleStopped = true` (it cannot be bought). Unlocking it answers `InventoryErrorCodes.SaleStopped` (`INVENTORY_ITEM_SALE_STOPPED`, server `ITEM_SALE_STOPPED`); upgrading it is allowed unless the panel turned that off.
- Shop: `Product.PhoneRequiredFor` (payment methods that need a verified phone for this player, from `phoneRequiredFor`), `Product.PhoneVerified`, `Product.NeedsPhoneFor(method)`, `ShopItem.PhoneRequiredFor` and `ShopItem.NeedsPhone` (for the store of this build). `zarinpal` from the server is shown as `PaymentMethods.Zarrinpal`.
- Logging (Farsi layer): the base layer (socket, session, chat, analytics) writes to its logger only when `Logging` is on (`NakamaFarsiOptions.Logging`, set from the PP config). New: `SwitchedLogger`.
- Username errors: `UserErrorCodes.ReasonSeparatorEdge` (`separator_edge`, what the server sends) and `ReasonTaken` (`taken`); `ReasonDotEdge` is `[Obsolete]`. When the server sends a bare code (errors in code mode), the SDK fills `Meta.reason` from the server code (`ApiError.ServerCode`), so `reason` is always there.
- Error texts: a placeholder the server sent no value for is no longer shown raw. `{retryAfter}` becomes "a few" / «چند», any other one is dropped (`ErrorCatalog.Fill`). A top-level `retryAfterSeconds` fills `{retryAfter}`. `OTP_TOO_SOON` without a wait (errors in code mode) gets the wait from the last code sent to the same number (`ApiError.RetryAfterSeconds`, `Meta.retryAfter`, filled text). New: `ApiClient.VerificationResendAt`.
- Chat (Farsi layer): `ChatClient.Rejoined` is raised on the main thread (through the client dispatcher), like `MessageReceived`.
- Phone change: `AuthProvider.VerifyPhoneChangeStep` answers a `PhoneChangeStep`: when the panel asks for a code to the old number first, the first right code gives `Done = false`, `WaitingForNewPhoneCode` and `NextChallenge` (the code sent to the new number); the second code gives `Done = true` and `User`. `VerifyPhoneChange` is `[Obsolete]` and now fails with `PHONE_NEW_CODE_SENT` after the first step instead of answering the unchanged user. `OtpChallenge.Stage` (`old` / `new`) and `OtpChallenge.SentTo` (shown number).
- Free ride: the chapter the SDK builds from the server's free-ride rewards (`campaign_freeride`) now has the key `StageProvider.FreeRideRewardsChapterKey` (`freeride-rewards`), so it no longer clashes with a real server chapter keyed `freeride` (the Police Patrol seed has one; `FreeRideChapterKey` names that chapter). A free-ride reward is `Unlocked` only when the player level reaches its `minLevel` (new `PlayerStage.MinLevel`); the chapter is unlocked from the lowest `minLevel`. Their `Mode` is `StageProvider.FreeRideMode`.
- Stages: `StageResult.Prizes` (economy prizes paid by this result: `PrizeKey`, `For` = `tier` / `milestone` / `freeride`, `Items`; item keys in Unity form) and `StageResult.PendingPrizes` (prizes the server will pay later, with `PrizeKey` or `PrizeGroupKey`). New model `StagePrize`.
- Coin purchases: `PaymentProvider.Initiate(productId, PaymentMethods.InApp, ...)` answers `PAYMENT_REWARD_PENDING` (meta `paymentId`) when the server took the coins but the reward is still being granted; the server retries it. A coin purchase that failed without taking coins no longer holds a one-time product for 45 minutes.
- OTP: `RequestLoginOtp` (sign-in or sign-up by phone, always `publication_otp_request`) and `RequestRecoverOtp` (a signed-in guest moves into the phone's account, always `account_phone_recover_request`). `ResendOtp` reuses the purpose saved by the first request (login, recover or password reset), so the silent device sign-in no longer turns a login resend into a recovery (`PHONE_NOT_REGISTERED` for a new phone). `RequestPhoneOtp` is `[Obsolete]`: it still picks the route from `HasSession` on the first request only.
- Payments: a successful payment whose reward is not granted yet answers `PAYMENT_REWARD_PENDING` (server code in `ApiError.ServerCode`); the store purchase is consumed only after the server verified the receipt; `RecheckPending` follows payments whose reward is pending; `Payment.RewardGranted`, `PaymentPoller.WaitForReward`, `PaymentPoller.IsVerified`.
- Myket: subscription products are left out of `ProductIAP.Load`, and `Buy` answers `SUBSCRIPTION_NOT_SUPPORTED` before Myket opens (`ProductIAP.SupportsSubscriptions`).
- Inventory: `Buy`, `Unlock`, `Upgrade` take an optional `requestId`; without one the SDK keeps the same id for retries of the same action until it succeeds or fails with a final error (network, 429, 5xx and `INVENTORY_BUSY_TRY_AGAIN` keep it), so a retry never charges twice. `Service` does the same when `requestId` is null. `InventoryProvider.IsRetryable`.
- Currencies: `CurrencyProvider.List` / `GetByKey` always read `economy_balances.wallet`; the storage `items` list no longer replaces it (coins showed 0 after the first storage reward).
- Prices: `PlayerItem.FinalPrices` (from `economy_inventory` `finalPrice`, tag discount applied; falls back to `Prices`), `PlayerItem.DiscountPercent`, `PlayerItem.HasDiscount`. Show `FinalPrices` on buy buttons: it is what `Buy` charges. Shop products already had `Product.FinalPrice` / `ShopItem.FinalPrice` (`finalToman`).
- Security: `Http Key` is gone (`PolicePatrolSdkConfig.httpKey`, `SdkOptions.HttpKey`, `NakamaFarsiConfig.httpKey`, `NakamaFarsiOptions.HttpKey`). Phone + password login, forgot / reset password and the sign-up OTP (`publication_otp_*`) now sign in silently with the device first when there is no session (`SystemInfo.deviceUniqueIdentifier`, or a stored id), then call the RPC with that session; a password or OTP login replaces the device session as before. Old config assets keep loading (the old field is ignored). New: `SdkOptions.DeviceId`, `NakamaFarsiOptions.DeviceId`, `NakamaFarsiClient.DeviceId`, `NakamaFarsiClient.EnsureDeviceSessionAsync`. Rotate any runtime http_key that was ever put in a build.
- Errors: fields the server sends next to `code` (the suspension notice `kind`, `until`, `reason`) are copied into `ApiError.Meta` when `meta` does not have them; date strings in error JSON stay as sent.
- Chat (Farsi layer): `JoinRoomAsync` keeps history by default (`persistence = true`); joined channels are joined again after the socket reconnects (`ChatClient.Rejoined`, `JoinedChannelIds`, `RejoinAsync`, `ForgetChannels`; logout forgets them).
- Stages: `StageErrorCodes.ServerOwned` (`STAGE_SERVER_OWNED`, the server owns this stage's result, for example a cup match; do not retry and do not drop a saved result because of it).
- Free ride: `campaign_freeride_claim` answering `REWARD_LIMITED` comes back as a `StageResult` with `RewardLimited` = the reason (`cooldown` / `daily_limit`), `IsRewardLimited`, `NextRewardAt` and `RewardsLeftToday`, not as an error. Paid claims carry `XpGained`, `Xp`, `Level`, `NextRewardAt` and `RewardsLeftToday`. `StageProvider.Start` for a free-ride stage still makes a local id without a server call; the server limits rewards by the group cooldown and the daily limit, not by the attempt time.
- Ledger: `LedgerKinds` match the server kinds (`Purchase`, `Gift`, `Asset`, `Stage`, `Prize`, `Admin`, `Initial`, `Other`). `GiftCode` (now `gift`), `AdminAdd` and `AdminUse` (now `admin`) are `[Obsolete]` aliases; `CheatCode` is `[Obsolete]` because the server has no such kind.
- Content Publish: a "Make live after upload" toggle (on by default, as before). Off sends `activate: false`, so a key with only `content:write` uploads a ready pack without `PACK_ACTIVATE_DENIED`; `ContentApi.PublishAsync(..., activate)` already had the parameter.
- Error texts: the cached catalog is reloaded when it is older than its `cacheSeconds` or `NakamaFarsiClient.ErrorCatalogTtl` (30 min) on the next server error and when the app resumes (at most once a minute); `NakamaFarsiClient.RefreshErrorCatalogIfStaleAsync`, `IsErrorCatalogStale`, and `PolicePatrolSdk.RefreshErrorTexts` force a reload.
- OTP: the pending phone code (shown phone, purpose, expiry from `expiresIn`, 10 min if absent) is saved in the SDK store (PlayerPrefs in Unity) and restored on the next start, so `VerifyOtp` / `ResetPassword` / `ResendOtp` work after the game was closed while the player read the SMS. Cleared on success, on logout and when it expires. New: `ApiClient.VerificationExpiresAt`.
- Asset Sync: ids that differ only in case (`Tiggo8` / `tiggo8`) are reported as duplicates and block the sync (`AssetPaths.Duplicates`, `AssetPaths.IdKey`), because item keys are lower-cased for the server.
- Samples: `Samples~` is now in the package (it was left out by `.gitignore`), adapted to this API (reward pending, consume rule, `RewardPendingPaymentIds`). New sample Police Patrol Mission Runner: the saved result is sent before a new attempt starts (no race with `Start`), network / busy errors keep it and block the new attempt, `STAGE_SERVER_OWNED` keeps it aside instead of deleting it. UnityCheck and UnityCompileCheck compile every sample.

## 0.6.0 — 2026-11-15

- Runs on the nakama-farsi server through `com.nakamafarsi.sdk`; the 0.5.21 public API of guide sections 1–8 is unchanged.
- Item keys: the server keeps keys lower case (`tiggo8`) with the Unity id in `metadata.gameId`; the providers translate both ways, so game code keeps `Tiggo8`.
- Error codes the server renamed come back with their 0.5.x names (`ApiError.ServerCode` has the new one).
- Phone + password sign-in (`LoginWithPhone`), password reset by SMS (`ForgotPassword` / `ResetPassword`, `ResendOtp`), `SetPassword` and `UpdatePassword` work as in 0.5.x (account plugin RPCs); `Login` with a wrong username or password answers `AUTH_INVALID_CREDENTIALS`.
- Sign-ins that return a session token (phone code, recovery, password) switch to a refreshable session through the number's login key.
- Config: optional `Http Key` for these calls before any device login.
- `PolicePatrolStats.Add` reports design events (id = stat key); `PolicePatrolAnalytics` is new.
- Editor tools use the new editor endpoints (assets, shop cards, stat cards, content packs) with devkit API keys.
- Not in 0.6.0: providers outside the guide (news, FAQ, quizzes, social, support chat, tasks, chance games, leaderboards, gifts, avatars, catalog lists).
