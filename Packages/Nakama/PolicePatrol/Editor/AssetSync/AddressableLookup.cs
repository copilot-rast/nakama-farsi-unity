using System;

namespace PolicePatrol.Sdk.Editor
{
    public static class AddressableLookup
    {
        public static Func<string, string> AddressOf { get; set; }

        public static Func<string, string> GuidOf { get; set; }
    }
}
