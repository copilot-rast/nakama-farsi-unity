# راهنمای کوتاه یونیتی

این پکیج همان کلاینت رسمی Nakama است که لایهٔ nakama-farsi داخلش قرار گرفته. فقط همین یک پکیج را نصب کنید.

## ۱. نصب

این خط را به `Packages/manifest.json` اضافه کنید:

```json
"com.nakamafarsi.unity": "<آدرس ریپو>?path=/Packages/Nakama#dev"
```

پکیج `com.heroiclabs.nakama-unity` را جداگانه نصب نکنید؛ داخل همین پکیج هست.

## ۲. تنظیم

۱. از منوی Tools > Nakama Farsi > Create SDK Config فایل تنظیمات را بسازید.
۲. آدرس سرور، کلید سرور (server key) و زبان `fa` را وارد کنید.
۳. اگر بازی درگاه زرین‌پال یا زیبال دارد، آدرس برگشت (مثلاً `mygame://payment`) را هم بنویسید.

## ۳. ورود

```csharp
var client = NakamaFarsiRunner.Initialize(NakamaFarsiConfig.Load());
await client.LoginWithDeviceAsync(SystemInfo.deviceUniqueIdentifier);
```

نشست خودش ذخیره و تمدید می‌شود و سوکت هم خودش وصل می‌شود.

ورود با پیامک:

```csharp
var sent = await client.Phone.RequestCodeAsync("09121234567");
var result = await client.Phone.VerifyAsync(sent.Phone, code);
```

پیشرفت بازیکن مهمان روی همان شماره می‌ماند. اگر `result.NeedsProfile` درست بود، نام نمایشی بازیکن را بپرسید.

روش‌های فعال را قبل از ورود بخوانید و فقط دکمهٔ همان‌ها را نشان دهید:

```csharp
var methods = await client.Email.LoginMethodsAsync();
bool google = methods.IsEnabled("google");
```

ورود با گوگل (توکن شناسهٔ گوگل را از پلاگین Google Sign-In بگیرید؛ شناسهٔ کلاینت وب در `methods.GoogleWebClientId` است):

```csharp
await client.LoginWithGoogleAsync(idToken);
await client.LinkGoogleAsync(idToken);
```

اگر خطای `EMAIL_IN_USE` آمد، این ایمیل حساب رمزدار دارد. بازیکن اول با رمز وارد شود و بعد `LinkGoogleAsync` را صدا بزنید.

ایمیل و رمز، فراموشی رمز و تأیید ایمیل:

```csharp
await client.Email.LoginAsync(email, password, create: true);
await client.Email.RequestPasswordResetAsync(email);
await client.Email.ConfirmPasswordResetAsync(email, code, newPassword);
await client.Email.SendVerificationAsync();
await client.Email.ConfirmVerificationAsync(code);
```

جواب درخواست کد برای هر ایمیلی یکی است، چه حساب داشته باشد چه نه. اگر ورود خطای `EMAIL_NOT_VERIFIED` داد، `RequestVerifyCodeAsync(email)` و `ConfirmVerifyCodeAsync(email, code)` را بدون نشست صدا بزنید و دوباره وارد شوید.

## ۴. صدا زدن سرور

برای هر RPC سرور یک تابع آماده هست:

```csharp
var boards = await client.Rpcs.Leaderboardx.ListAsync();
var tasks = await client.Rpcs.Economy.TasksListAsync();
```

* همه‌چیز اول از سوکت می‌رود و اگر سوکت قطع بود از HTTP.
* جواب خام سرور همیشه در `Raw` هست.
* خطای سرور به شکل `ApiException` می‌آید. کد خطا در `Error.Code` و متن آن در `Error.Message` است.

## ۵. خرید

```csharp
await client.Payments.BuyAsync(productId, PaymentMethods.Coins);          // با سکه
await NakamaFarsiStore.SetupAsync(client);                               // یک بار بعد از ورود
await NakamaFarsiStore.BuyAsync(productId);                              // کافه‌بازار یا مایکت
await NakamaFarsiGateway.BuyAsync(productId, PaymentMethods.ZarinPal);   // درگاه
```

* برای بازار از منوی Tools > Nakama Farsi > Store > Install Poolakey (Cafe Bazaar) کتابخانهٔ پولکی را نصب کنید.
* برای مایکت گزینهٔ Build for Myket را بزنید.
* وقتی سرور در حالت آزمایشی است یا بازی روی گوشی اندروید اجرا نمی‌شود، یک فروشگاه آزمایشی جای بازار و مایکت کار می‌کند و پولی گرفته نمی‌شود.
* ارسال خرید به سرور، تلاش دوباره و مصرف خرید (consume) را خود پکیج انجام می‌دهد. خریدی که به سرور نرسیده باشد، در اجرای بعدی بازی خودش ثبت می‌شود.

## ۶. چت و استیکر

```csharp
var room = await client.Chat.JoinRoomAsync("lobby");
client.Chat.MessageReceived += m => Show(m.IsSticker ? m.StickerUrl : m.Text);
await client.Chat.SendTextAsync(room.Id, "سلام");
await client.Chat.SendStickerAsync(room.Id, "happy/smile");
```

اگر سقف پیام روزانه پر شده باشد یا بازیکن آن استیکر را نداشته باشد، `ApiException` با کد و متن سرور می‌آید.

## ۷. نمونه‌ها

از Package Manager دو نمونهٔ Quick Start و Payments را وارد پروژه کنید.

## ۸. به‌روزرسانی پکیج

تابع‌های آمادهٔ همهٔ بازی‌ها در یک جا هستند و هیچ symbol تازه‌ای لازم ندارند. با هر نسخهٔ تازه فقط تابع یا فیلد تازه اضافه می‌شود. پس کدی که با نسخهٔ قبلی کامپایل می‌شد، با نسخهٔ تازه هم کامپایل می‌شود.

* فیلدهای عددی و بولی همه nullable هستند. اگر سرور قدیمی فیلدی را نفرستد، مقدارش `null` می‌ماند.
* فیلدی که پکیج هنوز نمی‌شناسد در `Extra` و `Raw` می‌ماند و خطا نمی‌دهد.
* تغییری که کد بازی را بشکند فقط با بالا رفتن عدد دوم نسخه (مثلاً `3.24`) می‌آید و در CHANGELOG نوشته می‌شود.
