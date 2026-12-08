using System;
using System.Collections.Generic;
using System.Linq;
using PolicePatrol.Sdk.Inventory;

namespace PolicePatrol.Sdk.Helicopters
{
    public sealed record HelicopterText(string Fa, string En)
    {
        public string Get(string lang) => string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase) ? (string.IsNullOrEmpty(En) ? Fa : En) : (string.IsNullOrEmpty(Fa) ? En : Fa);

        public override string ToString() => Get("fa");
    }

    public sealed record HelicopterStat(double Base, double Bonus, double Total);

    public sealed record HelicopterPart(
        string Key,
        string ServerKey,
        int Level,
        HelicopterText Name,
        ItemPrice Price,
        bool Free,
        bool Owned,
        bool Equipped,
        string Requires,
        IReadOnlyDictionary<string, double> Parameters);

    public sealed record HelicopterSlot(
        string Key,
        string Name,
        string Title,
        string Group,
        bool Paint,
        int Level,
        int MaxLevel,
        string Installed,
        int InstalledLevel,
        string Default,
        HelicopterPart Next,
        HelicopterPart[] Parts)
    {
        public HelicopterText Label { get; init; }

        public bool IsMaxed => !Paint && MaxLevel > 0 && Level >= MaxLevel;

        public HelicopterPart Find(string partKey) => Parts?.FirstOrDefault(p => p.Key == partKey || p.ServerKey == partKey);
    }

    public sealed record HelicopterView(
        string Key,
        string ServerKey,
        string GameId,
        string ItemId,
        HelicopterText Name,
        bool Owned,
        bool Starter,
        bool Equipped,
        bool ForSale,
        ItemPrice Price,
        int UnlockLevel,
        bool Unlocked,
        bool UnlockedEarly,
        bool CanUnlockEarly,
        ItemPrice[] UnlockPrices,
        string Paint,
        bool PaintDefault,
        HelicopterSlot[] Slots,
        IReadOnlyDictionary<string, HelicopterStat> Stats)
    {
        public HelicopterSlot Slot(string slot) => Slots?.FirstOrDefault(s => string.Equals(s.Key, HelicopterSlots.Normalize(slot) ?? slot, StringComparison.OrdinalIgnoreCase));

        public HelicopterSlot PaintSlot => Slots?.FirstOrDefault(s => s.Paint);

        public HelicopterStat Stat(string name) => Stats != null && Stats.TryGetValue(name, out var s) ? s : null;
    }

    public sealed record HelicopterList(DateTimeOffset? ServerTime, bool Adopted, string Selected, HelicopterView[] Helicopters)
    {
        public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.UtcNow;

        public TimeSpan ServerOffset => ServerTime.HasValue ? ServerTime.Value - ReceivedAt : TimeSpan.Zero;

        public HelicopterView Equipped => Helicopters?.FirstOrDefault(h => h.Equipped);

        public HelicopterView[] Owned => Helicopters?.Where(h => h.Owned).ToArray() ?? Array.Empty<HelicopterView>();

        public HelicopterView Find(string key) => Helicopters?.FirstOrDefault(h => h.Key == key || h.ServerKey == key || (!string.IsNullOrEmpty(h.GameId) && string.Equals(h.GameId, key, StringComparison.OrdinalIgnoreCase)));
    }
}
