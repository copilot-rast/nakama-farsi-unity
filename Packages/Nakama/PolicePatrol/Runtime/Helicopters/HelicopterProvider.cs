using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Inventory;

namespace PolicePatrol.Sdk.Helicopters
{
    public static class HelicopterProvider
    {
        public static void List(Action<ApiResult<HelicopterList>> onComplete) => List(null, onComplete);

        public static void List(string helicopterKey, Action<ApiResult<HelicopterList>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var body = new JObject();
                if (!string.IsNullOrEmpty(helicopterKey))
                {
                    body["helicopterKey"] = c.Items.ToServer(helicopterKey);
                }

                var r = await c.Rpc("pp_heli_list", body, true).ConfigureAwait(false);
                var at = DateTimeOffset.UtcNow;
                var helis = Mapping.Each(r, "helicopters", h => Helicopter(c, h));
                return new HelicopterList(J.Time(r, "serverTime"), J.Bool(r, "adopted"), c.Items.ToGame(J.Str(r, "selected")), helis) { ReceivedAt = at };
            }, null, "pp_heli_list");

        public static void Adopt(IEnumerable<HelicopterAdoptEntry> helicopters, string selected, Action<ApiResult<HelicopterAdoptResult>> onComplete) =>
            PolicePatrolSdk.Run(onComplete, async c =>
            {
                var list = new JArray();
                foreach (var h in helicopters ?? Enumerable.Empty<HelicopterAdoptEntry>())
                {
                    if (h == null || string.IsNullOrEmpty(h.Id))
                    {
                        continue;
                    }

                    var levels = new JObject();
                    foreach (var p in h.Levels ?? new Dictionary<string, int>())
                    {
                        if (p.Value > 0)
                        {
                            levels[HelicopterSlots.Normalize(p.Key) ?? p.Key] = p.Value;
                        }
                    }

                    var o = new JObject
                    {
                        ["id"] = h.Id,
                        ["parts"] = new JArray((h.Parts ?? new List<string>()).Where(x => !string.IsNullOrEmpty(x)).Select(c.Items.ToServer)),
                        ["levels"] = levels,
                    };
                    if (!string.IsNullOrEmpty(h.Paint))
                    {
                        o["paint"] = h.Paint;
                    }

                    list.Add(o);
                }

                var body = new JObject { ["helicopters"] = list };
                if (!string.IsNullOrEmpty(selected))
                {
                    body["selected"] = selected;
                }

                var r = await c.Rpc("pp_heli_adopt", body, false, true).ConfigureAwait(false);
                var at = DateTimeOffset.UtcNow;
                var helis = Mapping.Each(r, "helicopters", h => Helicopter(c, h));
                return new HelicopterAdoptResult(
                    J.Time(r, "serverTime"),
                    J.Str(r, "mode"),
                    J.Bool(r, "adopted"),
                    J.Bool(r, "alreadyAdopted"),
                    J.Long(r, "value"),
                    Mapping.Each(r, "granted", g => new HelicopterAdoptGrant(c.Items.ToGame(J.Str(g, "key")), J.Str(g, "kind"), c.Items.ToGame(J.Str(g, "parent")), Price(g?["price"]))),
                    Mapping.Each(r, "skipped", s => new HelicopterAdoptSkip(c.Items.ToGame(J.Str(s, "key")), J.Str(s, "reason"))),
                    Mapping.Arr(r, "equipped").Where(x => x.Type == JTokenType.String).Select(x => c.Items.ToGame((string)x)).ToArray(),
                    c.Items.ToGame(J.Str(r, "selected")),
                    helis) { ReceivedAt = at };
            }, null, "pp_heli_adopt");

        public static void Buy(string key, Action<ApiResult<ItemChange>> onComplete, string requestId = null) => InventoryProvider.Buy(key, onComplete, requestId);

        public static void UnlockWithGem(string helicopterKey, Action<ApiResult<ItemChange>> onComplete, string requestId = null) => InventoryProvider.Unlock(helicopterKey, onComplete, requestId);

        public static void Select(string helicopterKey, Action<ApiResult<EquipChange>> onComplete) => InventoryProvider.Equip(helicopterKey, onComplete);

        public static void Fit(string partKey, Action<ApiResult<EquipChange>> onComplete) => InventoryProvider.Equip(partKey, onComplete);

        public static void ResetPaint(string paintKey, Action<ApiResult<EquipChange>> onComplete) => InventoryProvider.Unequip(paintKey, onComplete);

        internal static ItemPrice Price(JToken t) => t is JObject ? InventoryProvider.Price(t) : null;

        internal static HelicopterText Text(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null)
            {
                return new HelicopterText(null, null);
            }

            if (t.Type == JTokenType.String)
            {
                return new HelicopterText((string)t, (string)t);
            }

            return new HelicopterText(J.Str(t, "fa"), J.Str(t, "en"));
        }

        internal static HelicopterPart Part(ApiClient c, JToken p)
        {
            var serverKey = J.Str(p, "key");
            c.Items.Learn(serverKey, J.Str(p, "gameId"));
            var parameters = (p?["parameters"] as JObject)?.Properties().Where(x => x.Value.Type == JTokenType.Integer || x.Value.Type == JTokenType.Float)
                .ToDictionary(x => x.Name, x => (double)x.Value, StringComparer.Ordinal) ?? new Dictionary<string, double>(StringComparer.Ordinal);
            return new HelicopterPart(
                c.Items.ToGame(serverKey),
                serverKey,
                J.Int(p, "level"),
                Text(p?["name"]),
                Price(p?["price"]),
                J.Bool(p, "free"),
                J.Bool(p, "owned"),
                J.Bool(p, "equipped"),
                string.IsNullOrEmpty(J.Str(p, "requires")) ? null : c.Items.ToGame(J.Str(p, "requires")),
                parameters);
        }

        internal static HelicopterView Helicopter(ApiClient c, JToken t)
        {
            if (!(t is JObject))
            {
                return null;
            }

            var serverKey = J.Str(t, "key");
            var gameId = J.Str(t, "gameId");
            c.Items.Learn(serverKey, gameId);
            var slots = Mapping.Each(t, "slots", s =>
            {
                var parts = Mapping.Each(s, "parts", p => Part(c, p));
                return new HelicopterSlot(
                    J.Str(s, "key"),
                    J.Str(s, "name"),
                    J.Str(s, "title"),
                    J.Str(s, "group"),
                    J.Bool(s, "paint"),
                    J.Int(s, "level"),
                    J.Int(s, "maxLevel"),
                    Blank(c.Items.ToGame(J.Str(s, "installed"))),
                    J.Int(s, "installedLevel"),
                    Blank(c.Items.ToGame(J.Str(s, "default"))),
                    s?["next"] is JObject n ? Part(c, n) : null,
                    parts)
                {
                    Label = s?["label"] is JObject l ? Text(l) : Text(s?["title"]),
                };
            });
            var stats = (t["stats"] as JObject)?.Properties().Where(x => x.Value is JObject)
                .ToDictionary(x => x.Name, x => new HelicopterStat(J.Num(x.Value, "base"), J.Num(x.Value, "bonus"), J.Num(x.Value, "total")), StringComparer.Ordinal)
                ?? new Dictionary<string, HelicopterStat>(StringComparer.Ordinal);
            return new HelicopterView(
                c.Items.ToGame(serverKey),
                serverKey,
                string.IsNullOrEmpty(gameId) ? null : gameId,
                J.Str(t, "itemId"),
                Text(t["name"]),
                J.Bool(t, "owned"),
                J.Bool(t, "starter"),
                J.Bool(t, "equipped"),
                J.Bool(t, "forSale"),
                Price(t["price"]),
                J.Int(t, "unlockLevel"),
                J.Bool(t, "unlocked"),
                J.Bool(t, "unlockedEarly"),
                J.Bool(t, "canUnlockEarly"),
                Mapping.Each(t, "unlockPrices", InventoryProvider.Price),
                Blank(c.Items.ToGame(J.Str(t, "paint"))),
                J.Bool(t, "paintDefault"),
                slots,
                stats);
        }

        private static string Blank(string s) => string.IsNullOrEmpty(s) ? null : s;
    }
}
