# PolicePatrol SDK (`com.policepatrol.sdk`) 0.9

Police Patrol client on the nakama-farsi server. The public API of SDK 0.5.21 (namespaces, classes, methods,
`ApiResult<T>`, error codes) is kept; underneath, every call goes through `com.nakamafarsi.sdk` (Nakama session,
socket-first RPC with HTTP fallback, devkit errors, analytics). Architecture and the provider → RPC table:
`docs/sdk/spec.md` in the server repository. Unity team guide (Persian): `handoff/sdk-guide-fa.md`.

## Install

From git only; there is no registry package. One line in `Packages/manifest.json`:

```json
"dependencies": {
  "com.nakamafarsi.unity": "https://github.com/copilot-rast/nakama-farsi-unity.git?path=/Packages/Nakama#dev"
}
```

Then add `POLICEPATROL_SDK` to Player › Scripting Define Symbols to turn on the Police Patrol layer.
Updates: Package Manager › the package › Update, or pin a commit instead of `#dev`.

`PolicePatrolSdkConfig` (Tools › PolicePatrol › Create SDK Config) gained `Server Key`, `Use Socket` and
`Analytics Sessions`; `Base Url` is the game server (Nakama HTTP port).

## Kept from 0.5.x

Guide sections 1–8: `AuthProvider` (device login, logout, phone OTP / recovery, phone change, phone + password login, password reset / set / change), `ProfileProvider`,
`CurrencyProvider`, `MetaProvider`, `InventoryProvider`, `StageProvider`, `LedgerProvider`, `FairPlayProvider`,
`StatsProvider`, `ShopProvider`, `PaymentProvider`, `ProductIAP`, `PolicePatrolStore` (Bazaar / Myket / test store),
`PolicePatrolSprites`, `IShopProductCard`, `PolicePatrolStats`, `IStatCard`, `IGoalCard`, `PolicePatrolAssets`,
`PolicePatrolAssetRegistry`, `PolicePatrolContent`, the store installers and the editor windows (Asset Sync, Car Sync, Helicopter Sync, Weapon Sync, Story Sync, POI Sync, Dialogue Sync, Environment Sync, AI Car Sync, Effects Sync, UI Sync, Core Sync, Shop Cards,
Stat Cards, Content Publish) with API keys from «ابزار توسعه › کلیدهای API».

AI Car Sync also carries the AI cars' vehicle settings (`Vehicle Setting/Enemy`, `Traffic`, `Backup`) and their cameras; Car Sync leaves them alone.

New: `PolicePatrolAnalytics` (design / progression / resource / business / error events, context, dimensions). During a stage the server fills the stage, car and car class of each event, so `SetMission` / `SetVehicle` are only needed outside a stage (0.9.2). Driving environment and collisions (0.9.5): `SetSurface`, `SetDayPeriod`, `SetWeather`, `DistanceOnRoad` / `DistanceOffroad`, `DistanceAtDay` / `DistanceAtNight`, `DistanceInSnow` / `DistanceInRain` / `DistanceInClear`, `Collision`, `CarCollision`, `TrafficCollision`, `CollisionWith(withCar, withTrafficCar)`, `CarDestroyedByCollision`.

New in 0.7 (guide sections 10–12): stage settings, star rules, criteria and milestone ids (`StageProvider`), the start with a car (`StageProvider.Start(stageKey, vehicleKey, ...)`), the trophy page, claim and the 1501 notification (`StatsProvider.Trophies`, `Claim`, `TrophyStepUnlocked`), split stats (`StatsProvider.Mine(keys, ...)`), design event helpers (`PolicePatrolEvents`), car and part profiles (`InventoryProvider.Get(type, withProfile, ...)`), equip / unequip (`InventoryProvider.Equip`, `Unequip`), and the routing table plus dry run in the Asset Sync window.

New in 0.9:

- Server data can require a connection. The `assets_manifest` answer carries `client.requireOnline` and `client.maxCacheAgeHours`; the SDK saves them with the time of the last online load. When the manifest call fails with a network error or a 5xx, `PolicePatrolAssets.LoadFolder` / `LoadAndApply` fail with `AssetErrorCodes.OnlineRequired` (`ASSETS_ONLINE_REQUIRED`) or `AssetErrorCodes.CacheTooOld` (`ASSETS_CACHE_TOO_OLD`) instead of using the cache; otherwise the cache is used as before. `PolicePatrolAssets.RequireOnline` and `MaxCacheAge` override the server (null = follow the server).
- Car condition and services: `CarProvider.Condition`, `StartService`, `FinishService` (with `skip`), `Report`, `Adopt`. Count down with `CarService.SecondsLeftAt(localNow)` / `SecondsLeftNow`, not with the device clock against `EndsAt`. Slots in the game enum order: `CarSlots.Of(slot)`, `FromIndex`, `ToIndex`.
- Stage results: `StageResult.CarWear`; send the drive with `CarWearFields.Build(distanceKm, offroadKm, brakeKm, condition)`. `StageProvider.Start` can fail with `StageErrorCodes.CarNeedsService` / `CarInService`.
- Guide sample: `Tests~/UnityCheck/Guide/Section13.cs`.

New in 0.9.9: player avatar. `ProfileProvider.SetAvatar` / `ClearAvatar` (`pp_avatar_set`), `GetAvatar` / `GetAvatars` (`pp_avatar_get`), `CurrentUser.AvatarId` from `account_me.avatarAssetId`, `PublicProfile.AvatarId` from `social_profile`. Details in `CHANGELOG.md` and the Unity guide, section 17 of the assets page.

New in 0.9.8: player settings sync. `SettingsProvider.Get` (`prefs_get`) and `SettingsProvider.Save` (`prefs_save`, revisions: 0 creates once, later saves are partial patches, a stale revision answers `PREFS_REVISION_CONFLICT` with the latest snapshot) in `PolicePatrol.Sdk.Settings`. Details in `CHANGELOG.md` and the Unity guide, section 15.

New in 0.9.7: helicopters in the server economy. `HelicopterProvider.List` (`pp_heli_list`) and `HelicopterProvider.Adopt` (`pp_heli_adopt`, once per player) in `PolicePatrol.Sdk.Helicopters`; buy, gem unlock, fit and paint go through `InventoryProvider` (`Buy`, `UnlockWithGem`, `Select`, `Fit`, `ResetPaint`). Details in `CHANGELOG.md` and the Unity guide, section 14.

New in 0.9.6: content and collections (console «محتوا و کالکشن‌ها»; in-game banners are one use case). `ContentProvider.GetContent(contentId)`, `GetContentByTitle(title)`, `GetCollection`, `GetCollectionItem(collectionId, CollectionItemMode)`, `PickFromCollection`, `GetAllCollections`, `ReportView` / `ReportViews`, `ReportClick` (each with a by-title form), `EnsureFile`, `PruneCache` (namespace `PolicePatrol.Sdk.Content`) over the core `MediaClient`. Each position in the game is a collection (console «جایگاه‌ها»); a content has a UUID `contentId`, a unique `title` and a display `label`. Disk cache by sha256, versions, `offline_allowed` / `force_online` on the collection, and the optional `BannerBillboard` component with `IBannerVideoPlayer` for the game's own video player. Details and video examples (`GlobalVideoPlayerService.PlayUrl`, `VideoStream`, `VideoFileResolver`): `Farsi/README.md` › Content and collections. `BannerBillboard` and the other Unity media helpers compile in `Farsi/Tests~/UnityCompileCheck` (real Unity modules), not in `UnityCheck` (stubs).

## Payments: reward pending and consume

- `ProductIAP.Buy`, `PaymentPoller.SubmitBilling` / `WaitForResult` and `PolicePatrolPayments.PayWithZarrinpal` answer `PAYMENT_REWARD_PENDING` (not success) when the payment succeeded but the reward is not granted yet. `ApiError.ServerCode` keeps the server code (`REWARD_PENDING`, `PRODUCT_ALREADY_BOUGHT`, `PRIZE_ALREADY_OWNED`) and `Meta["paymentId"]` the payment. The server retries the grant; `PaymentPoller.WaitForReward(paymentId)` and `ProductIAP.RecheckPending` follow it (`RecheckResult.RewardPendingPaymentIds`).
- The store purchase is consumed only after the server verified the receipt (status `success`, with or without the reward). Network errors, `STORE_UNAVAILABLE`, `STORE_MODE_CHANGED` and every answer that is not final keep it in the store, so `RecheckPending` sends it again. If you call `SubmitBilling` yourself, consume when `PaymentPoller.IsVerified(result)` is true.
- New codes in `PaymentErrorCodes`: `RewardPending`, `InProgress` (`PAYMENT_IN_PROGRESS`), `Expired`, `Closed`, `StoreModeChanged`, `SubscriptionNotSupported`.

## Develop

- `dotnet test "sdk/unity-pp/Tests~/PolicePatrol.Sdk.Tests"` (with `NF_IT_URL=http://127.0.0.1:7350` it also runs the guide flows against a server).
- `dotnet build "sdk/unity-pp/Tests~/UnityCheck"` compiles the Unity-only code of both packages against stubs.
- `python3 sdk/tools/write_meta.py sdk/unity-pp` after adding or moving files (GUIDs follow the 0.5.x scheme).
