# Nakama Farsi for Unity

This package is the official Nakama Unity client (Heroic Labs, `Packages/Nakama`) with the nakama-farsi layer built in under `Farsi/`. One package, one install. Heroic's files are not changed, so new upstream releases merge cleanly.

Package name: `com.nakamafarsi.unity`. Unity 2022.3 or newer. Newtonsoft.Json comes in through `com.unity.nuget.newtonsoft-json`.

## Install

Until the package is on our registry, add it from git in `Packages/manifest.json`:

```json
"com.nakamafarsi.unity": "<repository url>?path=/Packages/Nakama#dev"
```

Do not also install `com.heroiclabs.nakama-unity`; this package already contains it.

## Set up

1. Tools > Nakama Farsi > Create SDK Config. This makes `Assets/Resources/NakamaFarsiConfig.asset`.
2. Fill in the server URL (for example `https://api.example.com:443`), the server key, the language (`fa`) and, if the game uses ZarinPal or Zibal, the payment deep link (for example `mygame://payment`).
3. In code:

```csharp
var client = NakamaFarsiRunner.Initialize(NakamaFarsiConfig.Load());
await client.LoginWithDeviceAsync(SystemInfo.deviceUniqueIdentifier);
```

The session is saved and refreshed by itself. The socket connects after sign-in and reconnects when it drops.

## Calling the server

Every nakama-farsi RPC has a typed wrapper, grouped by module:

```csharp
var account = await client.Rpcs.Base.AccountGetAsync();
var boards  = await client.Rpcs.Leaderboardx.ListAsync();
var tasks   = await client.Rpcs.Economy.TasksListAsync();
var claim   = await client.Rpcs.Economy.TaskClaimAsync(new EconomyTaskClaimRequest { Key = "flickkick_daily_wins" });
```

- Calls go over the socket and fall back to HTTP when the socket is down. Reads are resent after a network error; writes are not.
- Payment calls always go over HTTP.
- `lang` is filled from the client language when the RPC takes it.
- Every response keeps the server JSON in `Raw`. A field whose shape differs from the generated type is left null and the rest still loads, so use `Raw` when a typed field is empty.
- A server error is an `ApiException` with `Error.Code`, `Error.Status`, `Error.Message` (already translated when the server sends text) and `Error.Meta`.

`client.CallRpcAsync(id, json)` calls any RPC by name.

## Phone (SMS) login

```csharp
var status = await client.Phone.StatusAsync();          // OtpEnabled, Phone, CodeLength
var sent   = await client.Phone.RequestCodeAsync("09121234567");
var result = await client.Phone.VerifyAsync(sent.Phone, code);
if (result.NeedsProfile) { /* ask for a display name, then base_account_update */ }
```

The player signs in with the device first. `VerifyAsync` links the number to that guest account (progress stays) or signs in to the account that already has the number, then swaps to a refreshable session. The one-time login key is never stored.

## Google and email login

```csharp
var methods = await client.Email.LoginMethodsAsync();   // IsEnabled("google"), GoogleWebClientId, PasswordReset
await client.LoginWithGoogleAsync(idToken);              // Google ID token from your Google Sign-In plugin
await client.LinkGoogleAsync(idToken);                   // add Google to the signed-in account
await client.Email.LoginAsync(email, password, create: true);
await client.Email.RequestPasswordResetAsync(email);     // same answer for every email
await client.Email.ConfirmPasswordResetAsync(email, code, newPassword);
await client.Email.SendVerificationAsync();              // signed in
await client.Email.ConfirmVerificationAsync(code);
```

`LoginMethodsAsync`, the password reset and `RequestVerifyCodeAsync` / `ConfirmVerifyCodeAsync` need no session; they call `/v2/login/...` with the server key. Errors keep the server code: `GOOGLE_NOT_CONFIGURED` (no client ID set in the console), `GOOGLE_AUDIENCE_MISMATCH`, `GOOGLE_TOKEN_INVALID`, `EMAIL_IN_USE` (sign in with the password, then link Google), `EMAIL_NOT_VERIFIED`, `LOGIN_METHOD_DISABLED`, `EMAIL_CODE_INVALID`, `EMAIL_CODE_EXPIRED`, `EMAIL_TOO_SOON`.

## Payments

```csharp
var catalog = await client.Payments.CatalogAsync();

var coins = await client.Payments.BuyAsync(productId, PaymentMethods.Coins);

await NakamaFarsiStore.SetupAsync(client);               // once, after sign-in
var store = await NakamaFarsiStore.BuyAsync(productId);   // Cafe Bazaar or Myket

var web = await NakamaFarsiGateway.BuyAsync(productId, PaymentMethods.ZarinPal);
```

- Store purchases: the SDK starts the payment, buys the SKU with the payment id as developer payload, sends the token, and consumes the purchase only after the server accepts it. While the store is down it retries for `SubmitTimeout`. `SetupAsync` also sends purchases that were made but never reached the server (`economy_purchase_review`).
- Store choice: when the server's store config is in sandbox, or the game is not running on an Android device, a test store is used that makes sandbox tokens the server accepts. A real build needs the store plugin: Tools > Nakama Farsi > Store > Install Poolakey (Cafe Bazaar), or Build for Myket. Build for Bazaar / Build for Myket switch the `NAKAMAFARSI_STORE_*` define and the Android libraries.
- Gateways: the SDK opens the payment page and waits until the player comes back (deep link or app focus), then reads the payment status.
- `client.Payments.Completed` fires for every finished purchase.
- Reward pending: when the server took the money but could not grant the reward yet (`rewardGranted: false`), the result has `Outcome = RewardPending`, `Error = PAYMENT_REWARD_PENDING` and the server code (`REWARD_PENDING`, `PRODUCT_ALREADY_BOUGHT` or `PRIZE_ALREADY_OWNED`) in `ServerError`. It is not a success: show "your purchase is being delivered". The server retries the grant itself; `WaitForRewardAsync(paymentId)` and `RecoverAsync` (it also reads `economy_payments_mine`) follow it up.
- Consume rule: a store purchase is consumed only after the server verified the receipt (`status: success`, reward granted or pending). Network errors, `STORE_UNAVAILABLE`, `STORE_MODE_CHANGED` and any other answer that is not final leave the purchase in the store, so `RecoverAsync` sends it again later. A rejected receipt (`failed`, `PAYMENT_EXPIRED`, `PAYMENT_CLOSED`) is not consumed either.
- Store setup errors (`STORE_CONFIGURATION_REJECTED`, `METHOD_UNAVAILABLE`, `STORE_MODE_CHANGED`) are not retried: the call returns at once with `Outcome = Pending`, `IsStoreNotReady = true` and the code in `Error`. Tell the player the purchase is saved; it is delivered by `RecoverAsync` once the server is fixed.
- Start errors: `PAYMENT_IN_PROGRESS` (an open payment for the same one-time product), `PRODUCT_ALREADY_BOUGHT` (also for Bazaar, Myket and gateways). `PurchaseErrors` has the codes.

## Chat and notifications

```csharp
var room = await client.Chat.JoinRoomAsync("lobby");
client.Chat.MessageReceived += m => Show(m.IsSticker ? m.StickerUrl : m.Text);
await client.Chat.SendTextAsync(room.Id, "salam");
await client.Chat.SendStickerAsync(room.Id, "happy/smile");
client.Notifications.Received += n => Debug.Log(n.Subject);
```

A message refused by the server (daily quota, sticker not owned or not allowed in this chat) throws `ApiException` with the server's code and text.

## Analytics

`client.Analytics` works with servers that have the analytics module. nakama-farsi does not have it yet, so the config's analytics session is off by default.

## Content and collections (in-game banners and other media)

The console area «محتوا و کالکشن‌ها» holds **contents** (shown as «محتواها») and **collections** (shown as «جایگاه‌ها», with the hint «هر جایگاه یک کالکشن از محتواهاست؛ بازی با آیدی جایگاه آن را می‌گیرد»). A content is one media item (image, sprite, mp4 video, audio) with one file per size (`small`, `medium`, `large`, `default`), each named by its sha256. Every content has a server id `contentId` (a UUID), a unique `title` the admin sets (`teaser_game_start`, `ad_tea`) and a display text `label`. A collection is an id the admin chooses with an ordered list of contents, a rotation (`random` or `sequential`), an offline policy and `cacheSeconds`.

A position in the game is a collection: `billboard_1`, the first splash, the main menu banner, `billboard_hemmat`. A slot that shows one thing, like the game-start teaser, is a collection with one item. A small, medium and large banner are simply three collections. Billboards are one use case.

`client.Media` (`NakamaFarsi.Sdk.Media.MediaClient`) reads them and keeps a disk cache. `NakamaFarsiRunner` sets it up with `persistentDataPath/NakamaMedia`, the platform and `Application.version`; outside the runner call `client.UseMedia(new MediaOptions { Root = … })`.

```csharp
var media = client.Media;
var item = await media.GetCollectionItemAsync("banner_small_1");                        // publication_collection_item, admin rotation
var rnd = await media.GetCollectionItemAsync("banner_small_1", CollectionItemMode.Random);  // also First, Sequential, At(i)
var all = await media.GetCollectionAsync("amusement_park");                             // publication_collection_get, every live item
var one = await media.GetContentAsync("5b0c7a2e-1f4d-4c1b-9a51-0d7e3c2b8f10");          // publication_content_get by contentId (UUID)
var named = await media.GetContentByTitleAsync("teaser_game_start");                    // same RPC by title
var ids = await media.GetAllCollectionsAsync();                                         // publication_collections, ids with versions
await media.ReportViewAsync("banner_small_1", item.ContentId);                          // publication_content_view (ReportViewsAsync: many, 20 per call)
var click = await media.ReportClickAsync("banner_small_1", item.ContentId);             // publication_content_click, click.Action
await media.ReportViewByTitleAsync("", "teaser_game_start");                             // view / click by title: ReportViewByTitle, ReportClickByTitle
var local = await media.PickFromCollectionAsync("amusement_park", CollectionItemMode.Random); // GetCollection + pick on the phone
media.GetCollectionItem("banner_small_1", r => { if (r.IsSuccess) … });                // callback style, on the main thread
```

**Content id and title.** Every content call takes either the `contentId` or the `title`; answers carry both (`result.ContentId`, `result.Title`, `content.Label` for display). The SDK sends `contentId` when it has one and `title` otherwise. A `contentId` that is not a UUID fails with `INVALID_ID`. The cache keeps each content under its `contentId` and an alias for its `title`, so `GetContent` and `GetContentByTitle` share one cached copy; a renamed title drops the old alias.

`CollectionItemMode.Default` (or no mode) uses the collection's rotation; `Sequential` is tracked per player on the server; `At(i)` is 0-based over the live items. `CollectionItemResult` has `Content`, `File`, `LocalPath`, `FileUrl`, `Index`, `Count`, `CollectionVersion` and `Source`: `Server`, `ServerUnchanged`, `Cache` (fresh copy, server skipped) or `OfflineCache`. When the file could not be downloaded, `LocalPath` is null and `FileError` says why. An empty collection gives `HasContent == false`.

**Cache and versions.** Everything lives under `NakamaMedia/meta`: each collection with its `version`, the collection list with the global version, each content with its numeric version, and the last pick of each collection. `GetCollection`, `GetAllCollections` and `GetContent` send `knownVersion`; `GetCollectionItem` sends `known` (`{contentId: version}` of the cached contents, keyed by `contentId`), so the server answers `unchanged` with only the id and version when the picked content is already cached. On `unchanged` the SDK answers from the cache; if the cache was lost it asks again without versions. `COLLECTION_NOT_FOUND` and `CONTENT_NOT_AVAILABLE` remove the entry from the cache.

**Files.** Files are named by sha256: `NakamaMedia/<sha256>.<ext>` (extension from the mime). A file on disk with the expected size is never downloaded again; a new download is checked for size and sha256 and deleted when it does not match (`CONTENT_FILE_CORRUPT`). Relative URLs (`/v2/content/media/…`) are resolved against the Nakama server (`MediaClient.ServerBaseUrl`). Two calls for the same file share one download. `media.PruneCache(maxBytes)` deletes files no cached collection or content uses, and with a cap also the oldest files that are not the last shown ones.

**Offline policy** (on the collection).

| `offlinePolicy` | server reachable | server unreachable |
| --- | --- | --- |
| `offline_allowed` | normal call; with `MediaOptions.SkipServerWhileFresh = true` the server is skipped while the cached collection is younger than `cacheSeconds` | cached collection; the item is picked on the phone with the same mode (sequential: the one after the last shown, random: not the last shown), only among contents whose file is on disk. Without a cached collection, the last pick of that collection |
| `force_online` | always asks the server | `ApiException` with `CONTENT_OFFLINE`, nothing stale |

Unreachable means a network error, a timeout, 408, 429 or 5xx. The policy comes from the cached collection or from the `GetAllCollections` list; with no cache at all the original error is thrown. `GetContent` falls back to the cached content (`ContentOfflineFallback`). Views that cannot be sent are kept (up to `MaxPendingViews`) and sent with the next report or `FlushPendingViewsAsync()`.

**Sizes.** `content.File` is the server's choice: the collection's `sizeClass` when set, else `default`, else large, medium, small (`exactSize = false`). `content.FileFor(size)` and `MediaRules.ChooseFile(files, size)` apply the same rule for another size.

**Video settings** (`content.Video`): `Loop`, `Autoplay`, `Muted`, `Volume`, `PlayOnVisible`, `RestartOnShow`, `Aspect` (`fit`, `fill`, `stretch`), `PlaybackSpeed`. **Sprite settings** (`content.Sprite`): `PixelsPerUnit`, `PivotX`, `PivotY`. **Action** (`content.Action`): `none`, `url` (`Url`, `Label`) or `screen` (`Value`, `Label`).

### Unity helpers

`NakamaFarsi.Sdk.Unity.Media.MediaUnity`:

- `LoadTexture(localPath)` → `Texture2D` (`LoadImage`; Unity decodes png and jpg, not webp), `ToSprite(texture, content.Sprite)` / `LoadSprite(localPath, settings)`.
- `LoadAudioClip(localPath, mime, (clip, error) => …)` coroutine: `UnityWebRequestMultimedia.GetAudioClip` on the local file, `AudioTypeFor(mime)` (mpeg → MPEG, ogg → OGGVORBIS, wav → WAV).
- `FileUrl(localPath)` → `file:///…`; `Video(result)` → `BannerVideo` with `HttpUrl`, `LocalPath`, `LocalUrl`, `Url` (local when on disk) and `Settings`.

### BannerBillboard (optional)

Add **Nakama Farsi › Banner Billboard** to a GameObject and set `collectionId`, the id of the position (or `contentId` / `contentTitle` for one content). `pick` chooses how the item is picked: `ServerDefault` (admin rotation), `ServerRandom`, `ServerSequential`, `ServerFirst`, `ServerIndex` (with `index`), all through `GetCollectionItem`, or `LocalRandom` / `LocalSequential`, which load the whole collection with `GetCollection` and pick on the phone. On enable it loads (`refreshSeconds` > 0 refreshes on a timer) and shows the item:

- image or sprite: texture on `targetRenderer` (material slot `materialIndex`, property `textureProperty`, empty = `_BaseMap` when the material has it, else `_MainTex`, set with a MaterialPropertyBlock), sprite on `spriteRenderer`, `onTexture` / `onSprite` UnityEvents for UI (`Image.sprite`, `RawImage.texture`);
- audio: clip on `audioSource` (plays when `playAudio`), `onAudio`;
- video: `IBannerVideoPlayer` from the `videoPlayer` field or the `VideoPlayer` property.

It reports one view per shown content, when `targetRenderer` / `spriteRenderer` becomes visible (`waitUntilVisible`). `Click()` sends the click and runs the action: `url` opens with `Application.OpenURL` (`openUrlActions`), every action also goes to `onAction(type, value)` so the game can open a screen. Events: `Shown`, `Failed`, `Clicked`. It uses `NakamaFarsiRunner.Client.Media` unless `Client` or `BannerBillboard.DefaultClient` is set. Nothing in it depends on game code.

### Video: plug in the game's player

The SDK does not ship a video player. `IBannerVideoPlayer` has three methods:

```csharp
public interface IBannerVideoPlayer
{
    bool Play(BannerVideo video);   // false = could not play, no view is reported
    void SetVisible(bool visible);  // the billboard became visible / hidden (PlayOnVisible)
    void Stop();
}
```

`video.Url` is the local `file://` URL when the file is cached, else the http URL. Both are stable (the URL carries the sha256), so a cache keyed by the URL, like `VideoFileResolver` (Hash128 of the URL), keeps working. Examples for Police Patrol:

```csharp
public sealed class GlobalBannerVideo : MonoBehaviour, IBannerVideoPlayer
{
    [SerializeField] private GlobalVideoPlayerService service;
    public bool Play(BannerVideo v) => service.PlayUrl(v.Url, v.Content?.Title, null, false, false, false);
    public void SetVisible(bool visible) { if (visible) service.Resume(); else service.Pause(); }
    public void Stop() => service.Stop();
}

public sealed class StreamBannerVideo : MonoBehaviour, IBannerVideoPlayer
{
    public bool Play(BannerVideo v) { VideoStream.Instance.Play(v.Url); return true; }
    public void SetVisible(bool visible) { }
    public void Stop() => VideoStream.Instance.Stop();
}
```

`GlobalVideoPlayerService.PlayUrl` and `InstituteQuizMediaPresenter.LoadVideo` pass the path through `VideoFileResolver.BuildVideoUrl`, which returns a `file://` URL as it is and skips the download; an http URL goes through `VideoFileResolver` as before. For a player that renders to a texture, call `video.Billboard.ApplyTexture(renderTexture)` so the billboard's renderer shows it. `VideoPlayerBannerVideo` (**Nakama Farsi › Banner Video (VideoPlayer)**) is that thin adapter for a plain `VideoPlayer`: RenderTexture of the file's size, loop, speed, mute, volume and aspect (`fit` → FitInside, `fill` → FitOutside, `stretch` → Stretch) from the settings, pause when hidden.

## Police Patrol layer

`PolicePatrol/` holds the Police Patrol API (`PolicePatrol.Sdk`, the same namespaces, classes and methods as `com.policepatrol.sdk` 0.5.x and 0.6.0) on top of this layer. Its assemblies compile only with the scripting symbol `POLICEPATROL_SDK`. The editor turns it on by itself when the project has `Resources/PolicePatrolSdkConfig.asset`, or from **Tools > Nakama Farsi > Police Patrol > Turn on**. Other games never see it.

```sh
cd Packages/Nakama/PolicePatrol/Tests~/PolicePatrol.Sdk.Tests && dotnet test   # NF_IT_URL=… for the guide flows on a server
cd ../UnityCheck && dotnet build                                              # Unity code, editor tools, samples and the legacy guide samples (Guide/)
```

## Regenerating the wrappers

All games share one generated layer (`NakamaFarsi.Sdk.Generated`, no define), so every project that installs the package sees every game's RPCs. The wrappers are always generated from every project at once:

```sh
tools/generate-all.sh                    # all projects in tools/projects.txt, then both gates; writes Rpcs.g.cs, tools/schema and the ApiCompatCheck usage file
tools/generate-all.sh --check            # same run, writes nothing; fails if the committed Rpcs.g.cs is stale
REV_combatrace=roadstorm-progress tools/generate-all.sh   # pin one project to another branch or commit
```

`tools/generate.sh` only forwards to `generate-all.sh`; the old `NF`, `REV`, `EXTRA` and `MODULES` variables are refused, because a run from one repository drops the other games' RPCs.

`tools/projects.txt` lists every server: `name path branch`. A new game backend is one more line. Every `integrations/<dir>` of every project is scanned, so a fork's own plugins need no extra setting. When two projects serve the same RPC, the C# type is the union of their fields; on a type conflict the first project in the list wins and the run prints a note.

`tools/rpc-exclude.txt` lists server-only RPCs that get no wrapper (one id and the reason per line).

### The gates

The run stops before it writes anything if:

1. **Coverage** (`tools/rpcschema`): an RPC that any project registers with `RegisterRpc` has no wrapper, or a registration cannot be read (for example an id built at run time). Fix the scanner or add the id to `rpc-exclude.txt` with a reason.
2. **API compatibility** (`tools/apicompat`): it compares the new `Rpcs.g.cs` with the one in `HEAD`. A removed or renamed class, property, method, module or `RpcIds` constant, a changed type, a changed JSON name or a changed method signature fails the run. New RPCs, new classes and new optional fields pass.
3. **JSON rules** (`tools/apicompat`, no override): every value-type field must be nullable (a field an older server does not send stays null), and every response and nested data class keeps `[JsonExtensionData] Extra`, so fields from newer servers are kept, not lost. `SdkJson` ignores unknown members, and a field whose type changed is skipped (`SdkJson.MemberSkipped`) while the rest loads; the full answer is always in `Raw`.

The schema step also keeps every field type from the committed `tools/schema/rpc-schema.json`: if a server now sends another type for an existing field, the old C# type stays, the run prints a note, and the value is still in `Raw`.

An intentional breaking change needs both a major or minor bump in `package.json` (for example `3.24.0-nf.1`) and `tools/generate-all.sh --allow-breaking`. Write the change in `CHANGELOG.md` and tell every game team before they update.

After a run, compile and test:

```sh
cd Packages/Nakama/Farsi/Tests~/ApiCompatCheck && dotnet build      # every old public member (OldApiUsage.g.cs) and the handoff snippets (Snippets/) against the new code
dotnet build -p:OldRpcs=/path/to/old/Rpcs.g.cs                       # the same snippets against an older Rpcs.g.cs (git show HEAD~1:...)
cd ../UnityCompileCheck && dotnet build && cd ../NakamaFarsi.Sdk.Tests && dotnet test
cd ../../../PolicePatrol/Tests~/UnityCheck && dotnet build && cd ../PolicePatrol.Sdk.Tests && dotnet test
cd tools && go test ./...
```

New runtime files need `.meta` files: `python3 tools/write_meta.py Packages/Nakama Farsi`.

## Tests

```sh
cd Packages/Nakama/Farsi/Tests~/NakamaFarsi.Sdk.Tests && dotnet test
NF_IT_URL=http://127.0.0.1:7450 NF_IT_KEY=<server key> NF_IT_CONSOLE_URL=http://127.0.0.1:7451 CONSOLE_USER=… CONSOLE_PASSWORD=… NF_IT_SERVER_LOG=<server log> dotnet test
cd ../UnityCompileCheck && dotnet build          # Unity runtime code and samples against UnityEngine reference assemblies
cd ../UnityEditorCompileCheck && dotnet build    # editor tools
```

## Layout

| Path | What |
| --- | --- |
| `Runtime/`, `Editor/`, `Runtime/Plugins` | Heroic's Nakama Unity client, unchanged |
| `Farsi/Runtime/Core` | options, session, socket, RPC client, errors |
| `Farsi/Runtime/Generated` | typed RPC wrappers (generated) |
| `Farsi/Runtime/Auth` | phone login |
| `Farsi/Runtime/Payments` | purchase flow, store selection, test store |
| `Farsi/Runtime/Social` | chat, notifications |
| `Farsi/Runtime/Media` | content and collections: media client, disk cache, rules |
| `Farsi/Runtime/Unity` | config asset, runner, Cafe Bazaar and Myket bridges, gateway return, banner billboard (`Unity/Media`) |
| `PolicePatrol/` | Police Patrol layer (`POLICEPATROL_SDK`) |
| `Farsi/Editor` | config menu, store install and switch tools |
| `Samples~` | Quick Start, Payments |
| `tools/` (repository root) | RPC schema scanner, wrapper generator, meta writer |
