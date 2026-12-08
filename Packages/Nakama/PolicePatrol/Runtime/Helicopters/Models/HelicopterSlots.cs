using System;
using System.Collections.Generic;

namespace PolicePatrol.Sdk.Helicopters
{
    public static class HelicopterSlots
    {
        public const string Speed = "helicopterspeed";
        public const string Maneuver = "helicoptermaneuver";
        public const string Body = "helicopterbody";
        public const string AntiBullet = "antibullet";
        public const string Paint = "colorbody";

        private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["helicopterspeed"] = Speed,
            ["speed"] = Speed,
            ["helicoptermaneuver"] = Maneuver,
            ["maneuver"] = Maneuver,
            ["helicopterbody"] = Body,
            ["body"] = Body,
            ["bodypower"] = Body,
            ["antibullet"] = AntiBullet,
            ["colorbody"] = Paint,
            ["paint"] = Paint,
            ["color"] = Paint,
        };

        public static string Normalize(string slot) => slot != null && Aliases.TryGetValue(slot.Trim(), out var key) ? key : null;
    }

    public static class HelicopterStats
    {
        public const string Speed = "speed";
        public const string Maneuver = "maneuver";
        public const string BodyPower = "bodyPower";
        public const string AntiBullet = "antiBullet";
    }

    public static class HelicopterErrorCodes
    {
        public const string Off = "HELICOPTERS_OFF";
        public const string TooManyHelicopters = "TOO_MANY_HELICOPTERS";
        public const string TooManyParts = "TOO_MANY_PARTS";
        public const string ItemNotFound = "ITEM_NOT_FOUND";
        public const string SkipNotForSale = "NOT_FOR_SALE";
        public const string SkipLevelTooLow = "LEVEL_TOO_LOW";
        public const string SkipValueCap = "VALUE_CAP";
        public const string SkipItemNotFound = "ITEM_NOT_FOUND";
    }
}
