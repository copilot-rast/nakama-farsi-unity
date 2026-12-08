using System;
using System.Collections.Generic;
using PolicePatrol.Sdk.Inventory;

namespace PolicePatrol.Sdk.Helicopters
{
    public sealed class HelicopterAdoptEntry
    {
        public string Id { get; set; }

        public List<string> Parts { get; set; } = new List<string>();

        public Dictionary<string, int> Levels { get; set; } = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        public string Paint { get; set; }
    }

    public sealed record HelicopterAdoptGrant(string Key, string Kind, string Parent, ItemPrice Price);

    public sealed record HelicopterAdoptSkip(string Key, string Reason);

    public sealed record HelicopterAdoptResult(
        DateTimeOffset? ServerTime,
        string Mode,
        bool Adopted,
        bool AlreadyAdopted,
        long Value,
        HelicopterAdoptGrant[] Granted,
        HelicopterAdoptSkip[] Skipped,
        string[] Equipped,
        string Selected,
        HelicopterView[] Helicopters)
    {
        public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.UtcNow;

        public bool IsOff => Mode == "off";
    }
}
