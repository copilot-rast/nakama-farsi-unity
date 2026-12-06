using System;
using System.IO;
using System.Collections.Generic;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;

namespace PolicePatrol.Sdk.Editor
{
    public static class ContentBuilder
    {
        public static string Build()
        {
            var settings = AddressablesSetup.Settings;
            if (!settings.BuildRemoteCatalog)
            {
                throw new InvalidOperationException("Press \"Set up\" first: remote content is not configured.");
            }

            var folder = settings.RemoteCatalogBuildPath.GetValue(settings);
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }

            AddressableAssetSettings.BuildPlayerContent(out var result);
            if (!string.IsNullOrEmpty(result.Error))
            {
                throw new InvalidOperationException("Addressables build failed: " + result.Error);
            }

            if (!Directory.Exists(folder) || !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any())
            {
                throw new InvalidOperationException("The build wrote nothing to " + folder + ". Put some content in a Remote group first.");
            }

            return folder;
        }

        public const string AddressListFile = "addresses.json";
        public const string PreviewFolder = "preview";

        private static readonly string[] PreviewExtensions = { ".mp3", ".ogg", ".wav", ".png", ".jpg", ".jpeg" };

        public static int WriteAddressList(string folder, bool previews)
        {
            var settings = AddressablesSetup.Settings;
            var root = Root(folder);
            var remote = Path.GetFullPath(settings.RemoteCatalogBuildPath.GetValue(settings)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var entries = new List<AddressableAssetEntry>();
            foreach (var group in settings.groups)
            {
                var bundled = group == null ? null : group.GetSchema<BundledAssetGroupSchema>();
                if (bundled == null || !bundled.IncludeInBuild)
                {
                    continue;
                }

                var build = Path.GetFullPath(bundled.BuildPath.GetValue(settings)).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (string.Equals(build, remote, StringComparison.Ordinal))
                {
                    group.GatherAllAssets(entries, true, true, false);
                }
            }

            var items = new List<JObject>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in entries)
            {
                var assetPath = entry.AssetPath ?? string.Empty;
                if (string.IsNullOrEmpty(entry.address) || string.IsNullOrEmpty(entry.guid) || AssetDatabase.IsValidFolder(assetPath) || !seen.Add(entry.address + "\n" + entry.guid))
                {
                    continue;
                }

                var file = assetPath.Length > 0 && File.Exists(assetPath) ? new FileInfo(assetPath) : null;
                var item = new JObject
                {
                    ["address"] = entry.address,
                    ["guid"] = entry.guid,
                    ["type"] = (entry.MainAssetType ?? AssetDatabase.GetMainAssetTypeAtPath(assetPath))?.Name ?? string.Empty,
                    ["labels"] = new JArray((entry.labels ?? new HashSet<string>()).OrderBy(l => l, StringComparer.Ordinal)),
                    ["assetPath"] = assetPath,
                    ["size"] = file?.Length ?? 0,
                };
                var ext = Path.GetExtension(assetPath).ToLowerInvariant();
                if (previews && file != null && Array.IndexOf(PreviewExtensions, ext) >= 0)
                {
                    var preview = PreviewFolder + "/" + entry.guid + ext;
                    var target = Path.Combine(root, PreviewFolder, entry.guid + ext);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Copy(assetPath, target, true);
                    item["preview"] = preview;
                }

                items.Add(item);
            }

            items.Sort((a, b) => string.CompareOrdinal((string)a["address"] + "\n" + (string)a["guid"], (string)b["address"] + "\n" + (string)b["guid"]));
            var list = new JObject { ["version"] = 1, ["items"] = new JArray(items) };
            File.WriteAllText(Path.Combine(root, AddressListFile), list.ToString(Formatting.None));
            return items.Count;
        }

        public static List<ContentFile> Describe(string folder)
        {
            var root = Root(folder);
            var platform = Path.GetFileName(root);
            var files = new List<ContentFile>();
            using (var sha = SHA256.Create())
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).OrderBy(path => path, StringComparer.Ordinal))
                {
                    var relative = file.Substring(root.Length + 1).Replace('\\', '/');
                    using (var stream = File.OpenRead(file))
                    {
                        var hash = sha.ComputeHash(stream);
                        files.Add(new ContentFile(platform + "/" + relative, BitConverter.ToString(hash).Replace("-", string.Empty).ToLowerInvariant(), stream.Length));
                    }
                }
            }

            return files;
        }

        public static string Zip(string folder, ICollection<string> only)
        {
            var root = Root(folder);
            var platform = Path.GetFileName(root);
            var zipPath = Path.Combine(Path.GetTempPath(), "policepatrol-content-" + platform + ".zip");
            if (File.Exists(zipPath))
            {
                File.Delete(zipPath);
            }

            using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
            {
                foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                {
                    var entry = platform + "/" + file.Substring(root.Length + 1).Replace('\\', '/');
                    if (only == null || only.Contains(entry))
                    {
                        archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
                    }
                }
            }

            return zipPath;
        }

        private static string Root(string folder) =>
            Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
}
