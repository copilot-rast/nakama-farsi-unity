using System.Collections.Generic;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Helicopters;
using PolicePatrol.Sdk.Inventory;
using NF = NakamaFarsi.Sdk;
using Xunit;

namespace PolicePatrol.Sdk.Tests
{
    public class HelicopterTests
    {
        private const string Part1 = "{\"key\":\"d1f7126a-f0f1-4e96-a505-cd5ab6deca1a\",\"gameId\":\"d1f7126a-f0f1-4e96-a505-cd5ab6deca1a\",\"level\":1,\"name\":{\"fa\":\"سرعت ۱\",\"en\":\"Speed +10 km/h\"},\"price\":{\"currencyKey\":\"coin\",\"amount\":30000},\"free\":false,\"owned\":true,\"equipped\":true,\"parameters\":{\"UpgradeSpeed\":10}}";

        private const string Part2 = "{\"key\":\"p-speed-2\",\"gameId\":\"p-speed-2\",\"level\":2,\"name\":{\"fa\":\"سرعت ۲\",\"en\":\"Speed +20 km/h\"},\"price\":{\"currencyKey\":\"coin\",\"amount\":60000},\"free\":false,\"owned\":false,\"equipped\":false,\"requires\":\"d1f7126a-f0f1-4e96-a505-cd5ab6deca1a\",\"parameters\":{\"UpgradeSpeed\":20}}";

        private const string White = "{\"key\":\"p-white\",\"gameId\":\"p-white\",\"level\":0,\"name\":{\"fa\":\"رنگ بدنه سفید\",\"en\":\"White\"},\"price\":null,\"free\":true,\"owned\":true,\"equipped\":false,\"parameters\":{}}";

        private const string Red = "{\"key\":\"p-red\",\"gameId\":\"p-red\",\"level\":0,\"name\":{\"fa\":\"رنگ بدنه قرمز\",\"en\":\"Red\"},\"price\":{\"currencyKey\":\"coin\",\"amount\":20000},\"free\":false,\"owned\":true,\"equipped\":true,\"parameters\":{}}";

        private static readonly string Heli = "{\"key\":\"as-350\",\"gameId\":\"AS-350\",\"itemId\":\"i-1\",\"name\":{\"fa\":\"AS-350\",\"en\":\"AS-350\"},\"owned\":true,\"starter\":true,\"equipped\":true,\"forSale\":false,\"price\":null,"
            + "\"unlockLevel\":0,\"unlocked\":true,\"unlockedEarly\":false,\"canUnlockEarly\":false,\"unlockPrices\":[],\"paint\":\"p-red\",\"paintDefault\":false,"
            + "\"slots\":[{\"key\":\"helicopterspeed\",\"name\":\"HelicopterSpeed\",\"title\":\"Speed\",\"label\":{\"fa\":\"سرعت\",\"en\":\"Speed\"},\"group\":\"Upgrade\",\"paint\":false,\"level\":1,\"maxLevel\":3,\"installed\":\"d1f7126a-f0f1-4e96-a505-cd5ab6deca1a\",\"installedLevel\":1,\"default\":\"\",\"next\":" + Part2 + ",\"parts\":[" + Part1 + "," + Part2 + "]},"
            + "{\"key\":\"colorbody\",\"name\":\"ColorBody\",\"title\":\"Color\",\"group\":\"Customization\",\"paint\":true,\"level\":0,\"maxLevel\":0,\"installed\":\"p-red\",\"installedLevel\":0,\"default\":\"p-white\",\"next\":null,\"parts\":[" + White + "," + Red + "]}],"
            + "\"stats\":{\"speed\":{\"base\":200,\"bonus\":10,\"total\":210},\"maneuver\":{\"base\":1,\"bonus\":0,\"total\":1}}}";

        private static readonly string H130 = "{\"key\":\"h130\",\"gameId\":\"H130\",\"itemId\":\"i-2\",\"name\":{\"fa\":\"H130\",\"en\":\"H130\"},\"owned\":false,\"starter\":false,\"equipped\":false,\"forSale\":true,\"price\":{\"currencyKey\":\"coin\",\"amount\":500000},"
            + "\"unlockLevel\":5,\"unlocked\":false,\"unlockedEarly\":false,\"canUnlockEarly\":true,\"unlockPrices\":[{\"currencyKey\":\"gem\",\"amount\":40}],\"paint\":\"\",\"paintDefault\":true,\"slots\":[],\"stats\":{}}";

        [Fact]
        public async Task ListIsReadIntoTypedHelicopters()
        {
            var t = Harness.Start();
            t.Routes["pp_heli_list"] = p => "{\"serverTime\":\"2026-12-08T10:00:00.000Z\",\"adopted\":true,\"selected\":\"as-350\",\"helicopters\":[" + Heli + "," + H130 + "]}";
            var r = await Harness.Call<HelicopterList>(HelicopterProvider.List);
            Assert.True(r.IsSuccess);
            Assert.True(r.Data.Adopted);
            Assert.Equal("AS-350", r.Data.Selected);
            Assert.Equal("AS-350", r.Data.Equipped.Key);
            Assert.Equal("as-350", r.Data.Equipped.ServerKey);
            Assert.Single(r.Data.Owned);

            var heli = r.Data.Find("AS-350");
            Assert.True(heli.Starter);
            Assert.Equal("p-red", heli.Paint);
            Assert.False(heli.PaintDefault);
            var speed = heli.Slot("Speed");
            Assert.Equal(1, speed.Level);
            Assert.Equal(3, speed.MaxLevel);
            Assert.False(speed.IsMaxed);
            Assert.Equal("سرعت", speed.Label.Get("fa"));
            Assert.Equal("Color", heli.PaintSlot.Label.Get("fa"));
            Assert.Equal(60000, speed.Next.Price.Amount);
            Assert.Equal("coin", speed.Next.Price.CurrencyId);
            Assert.Equal("d1f7126a-f0f1-4e96-a505-cd5ab6deca1a", speed.Next.Requires);
            Assert.Equal("سرعت ۲", speed.Next.Name.Get("fa"));
            Assert.Equal("Speed +20 km/h", speed.Next.Name.Get("en"));
            Assert.Equal(20, speed.Next.Parameters["UpgradeSpeed"]);
            Assert.Equal("p-white", heli.PaintSlot.Default);
            Assert.True(heli.PaintSlot.Find("p-white").Free);
            Assert.Null(heli.PaintSlot.Find("p-white").Price);
            Assert.Equal(210, heli.Stat(HelicopterStats.Speed).Total);

            var h130 = r.Data.Find("h130");
            Assert.True(h130.ForSale);
            Assert.False(h130.Unlocked);
            Assert.True(h130.CanUnlockEarly);
            Assert.Equal(40, h130.UnlockPrices[0].Amount);
            Assert.Equal(500000, h130.Price.Amount);
            Assert.Null(h130.Paint);
        }

        [Fact]
        public async Task ListSendsTheServerKey()
        {
            var t = Harness.Start();
            t.Routes["pp_heli_list"] = p => "{\"helicopters\":[]}";
            await Harness.Call<HelicopterList>(cb => HelicopterProvider.List("HU-1N", cb));
            Assert.Equal("hu-1n", (string)JObject.Parse(t.Calls[^1].Payload)["helicopterKey"]);
        }

        [Fact]
        public async Task AdoptSendsThePhoneStateAndReadsTheAnswer()
        {
            var t = Harness.Start();
            t.Routes["pp_heli_adopt"] = p => "{\"serverTime\":\"2026-12-08T10:00:00.000Z\",\"mode\":\"once\",\"adopted\":true,\"alreadyAdopted\":false,\"value\":90000,"
                + "\"granted\":[{\"key\":\"d1f7126a-f0f1-4e96-a505-cd5ab6deca1a\",\"kind\":\"heli_part\",\"parent\":\"as-350\",\"price\":{\"currencyKey\":\"coin\",\"amount\":30000}}],"
                + "\"skipped\":[{\"key\":\"p-red\",\"reason\":\"VALUE_CAP\"}],\"equipped\":[\"as-350\"],\"selected\":\"as-350\",\"helicopters\":[" + Heli + "]}";
            var entry = new HelicopterAdoptEntry { Id = "AS-350", Paint = "Red" };
            entry.Levels["Speed"] = 2;
            entry.Levels["Maneuver"] = 0;
            var r = await Harness.Call<HelicopterAdoptResult>(cb => HelicopterProvider.Adopt(new[] { entry }, "AS-350", cb));
            Assert.True(r.IsSuccess);
            var sent = JObject.Parse(t.Calls[^1].Payload);
            Assert.Equal("AS-350", (string)sent["helicopters"][0]["id"]);
            Assert.Equal(2, (int)sent["helicopters"][0]["levels"][HelicopterSlots.Speed]);
            Assert.Null(sent["helicopters"][0]["levels"][HelicopterSlots.Maneuver]);
            Assert.Equal("Red", (string)sent["helicopters"][0]["paint"]);
            Assert.Equal("AS-350", (string)sent["selected"]);

            Assert.True(r.Data.Adopted);
            Assert.False(r.Data.IsOff);
            Assert.Equal(90000, r.Data.Value);
            Assert.Equal(ItemKinds.HelicopterPart, r.Data.Granted[0].Kind);
            Assert.Equal("AS-350", r.Data.Granted[0].Parent);
            Assert.Equal(HelicopterErrorCodes.SkipValueCap, r.Data.Skipped[0].Reason);
            Assert.Equal(new[] { "AS-350" }, r.Data.Equipped);
            Assert.Single(r.Data.Helicopters);
        }

        [Fact]
        public async Task AdoptLimitsKeepTheServerCode()
        {
            var t = Harness.Start();
            t.Routes["pp_heli_adopt"] = p => new NF.RpcServerException("{\"code\":\"TOO_MANY_HELICOPTERS\",\"status\":400,\"meta\":{\"maxHelicopters\":10}}", 400);
            var r = await Harness.Call<HelicopterAdoptResult>(cb => HelicopterProvider.Adopt(new List<HelicopterAdoptEntry>(), null, cb));
            Assert.False(r.IsSuccess);
            Assert.Equal(HelicopterErrorCodes.TooManyHelicopters, r.Error.Code);
        }

        [Fact]
        public async Task PartBuyWithoutTheHelicopterHasItsOwnCode()
        {
            var t = Harness.Start();
            t.Routes["economy_item_buy"] = p => new NF.RpcServerException("{\"code\":\"PART_HELICOPTER_NOT_OWNED\",\"status\":400}", 400);
            var r = await Harness.Call<ItemChange>(cb => HelicopterProvider.Buy("p-speed-2", cb));
            Assert.False(r.IsSuccess);
            Assert.Equal(InventoryErrorCodes.PartHelicopterNotOwned, r.Error.Code);
        }
    }
}
