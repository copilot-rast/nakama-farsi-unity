using UnityEditor;
using UnityEditor.AddressableAssets;

namespace PolicePatrol.Sdk.Editor
{
    [InitializeOnLoad]
    public static class AddressableLookupResolver
    {
        static AddressableLookupResolver()
        {
            AddressableLookup.AddressOf = AddressOf;
            AddressableLookup.GuidOf = GuidOf;
        }

        private static string AddressOf(string guid)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            return settings == null || string.IsNullOrEmpty(guid) ? null : settings.FindAssetEntry(guid)?.address;
        }

        private static string GuidOf(string address)
        {
            var settings = AddressableAssetSettingsDefaultObject.GetSettings(false);
            if (settings == null || string.IsNullOrEmpty(address))
            {
                return null;
            }

            foreach (var group in settings.groups)
            {
                if (group == null)
                {
                    continue;
                }

                foreach (var entry in group.entries)
                {
                    if (entry != null && entry.address == address && !string.IsNullOrEmpty(entry.guid))
                    {
                        return entry.guid;
                    }
                }
            }

            return null;
        }
    }
}
