using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using PolicePatrol.Sdk.Assets;
using UnityEditor;
using UnityEngine;

namespace PolicePatrol.Sdk.Editor
{
    public sealed class CarSyncSession
    {
        public CarSyncSession(CarSyncSchema schema, CarSyncPull pull, AssetScanResult scan, IReadOnlyList<CarSyncLocal> locals, CarSyncPushPlan plan, string family = CarSyncFamilies.All)
        {
            Family = family ?? CarSyncFamilies.All;
            Schema = schema;
            Pull = pull;
            Scan = scan;
            Locals = locals;
            Plan = plan;
            Shorts = CarSyncPlan.ShortNames(schema);
        }

        public string Family { get; }

        public CarSyncSchema Schema { get; }

        public CarSyncPull Pull { get; }

        public AssetScanResult Scan { get; }

        public IReadOnlyList<CarSyncLocal> Locals { get; }

        public CarSyncPushPlan Plan { get; }

        public Dictionary<string, string> Shorts { get; }

        public string ShortOf(string type) => type != null && Shorts.TryGetValue(type, out var s) ? s : type;

        public string OwnerOf(string type, string path) => CarSyncPlan.OwnerOf(Pull.Owners ?? Schema.Owners, Pull.DefaultOwner ?? Schema.DefaultOwner, ShortOf(type), path);

        public ScannedAsset Local(string assetId, string sourceGuid) =>
            Scan.Find(assetId) ?? (string.IsNullOrEmpty(sourceGuid) ? null : Scan.Assets.FirstOrDefault(a => a.Guid == sourceGuid));
    }

    public static class CarSyncRunner
    {
        public const int AckBatch = 200;

        public static async Task<CarSyncSession> CheckAsync(AssetSyncSettings settings, string family = CarSyncFamilies.All)
        {
            var api = new CarSyncApi(settings);
            var schema = await api.SchemaAsync() ?? new CarSyncSchema();
            var all = await api.PullAsync() ?? new CarSyncPull();
            var scan = AssetScanner.Scan(settings);
            var types = new HashSet<string>(schema.Types.Select(t => t.Type));
            var locals = scan.Assets.Where(a => a.Info != null && types.Contains(a.Info.Type))
                .Select(a => new CarSyncLocal(a.AssetId, a.Guid, a.Info.Type, a.Info.Folder, a.Info.Name, a.Data, a.Info.Hash))
                .Where(l => CarSyncPlan.InFamily(family, CarSyncPlan.FamilyOf(l.AssetId, l.Type, l.Folder, schema, all))).ToList();
            var pull = CarSyncPlan.ForFamily(all, schema, family);
            return new CarSyncSession(schema, pull, scan, locals, CarSyncPlan.PlanPush(locals, pull, schema), family);
        }

        public static async Task<string> PullAsync(AssetSyncSettings settings, CarSyncSession session, bool applyDeletes)
        {
            var warnings = new List<string>();
            var created = CreateMissing(session, warnings);
            var scan = created > 0 ? AssetScanner.Scan(settings) : session.Scan;
            var options = AssetScanner.Options(scan.References);
            var touched = new List<(CarSyncPullItem Item, ScannedAsset Asset)>();
            int applied = 0, held = 0, kept = 0;

            try
            {
                foreach (var item in session.Pull.Items)
                {
                    var local = scan.Find(item.AssetId) ?? (string.IsNullOrEmpty(item.SourceGuid) ? null : scan.Assets.FirstOrDefault(a => a.Guid == item.SourceGuid));
                    if (local == null)
                    {
                        warnings.Add(item.AssetId + ": no local asset in the synced folders (" + (item.Folder ?? string.Empty) + ").");
                        continue;
                    }

                    var merge = CarSyncPlan.Merge(local.Data, item, path => session.OwnerOf(item.Type, path));
                    held += merge.Held.Count;
                    kept += merge.Kept.Count;
                    if (merge.Applied.Count == 0)
                    {
                        continue;
                    }

                    AssetScanner.Addressables(options).Context = item.AssetId;
                    Undo.RecordObject(local.Asset, "Garage Sync pull");
                    warnings.AddRange(AssetObjectJson.Apply(merge.Data, local.Asset, options).Warnings.Select(w => item.AssetId + "." + w));
                    EditorUtility.SetDirty(local.Asset);
                    touched.Add((item, local));
                    applied++;
                }
            }
            finally
            {
                AssetDatabase.SaveAssets();
            }

            warnings.AddRange(AssetScanner.Addressables(options).Warnings.Distinct());
            AssetScanner.Addressables(options).Warnings.Clear();

            var acks = new JArray(touched.Select(t => new JObject
            {
                ["assetId"] = t.Item.AssetId,
                ["version"] = t.Item.Version,
                ["sourceGuid"] = t.Asset.Guid,
                ["data"] = AssetObjectJson.Write(t.Asset.Asset, options),
            }));

            var deletes = new JArray();
            var removed = 0;
            if (applyDeletes)
            {
                foreach (var d in session.Pull.Deletes)
                {
                    var local = scan.Find(d.AssetId) ?? (string.IsNullOrEmpty(d.SourceGuid) ? null : scan.Assets.FirstOrDefault(a => a.Guid == d.SourceGuid));
                    if (local != null && !AssetDatabase.DeleteAsset(local.Path))
                    {
                        warnings.Add(d.AssetId + ": could not delete " + local.Path + ".");
                        continue;
                    }

                    removed += local != null ? 1 : 0;
                    deletes.Add(d.AssetId);
                }
            }

            var api = new CarSyncApi(settings);
            var answer = new CarSyncAckAnswer();
            for (var start = 0; start < Math.Max(acks.Count, deletes.Count); start += AckBatch)
            {
                var part = await api.AckAsync(new JArray(acks.Skip(start).Take(AckBatch)), new JArray(deletes.Skip(start).Take(AckBatch)));
                answer.Acked.AddRange(part.Acked);
                answer.Stale.AddRange(part.Stale);
                answer.Missing.AddRange(part.Missing);
                answer.Deleted.AddRange(part.Deleted);
            }

            var text = $"Pulled {applied} card(s), created {created}, deleted {removed}. Server confirmed {answer.Acked.Count}.";
            if (held > 0)
            {
                text += $"\n{held} field(s) wait for a conflict choice in the console ({CarSyncPlan.ConsolePath(session.Family)}).";
            }

            if (kept > 0)
            {
                text += $"\n{kept} field(s) are owned by Unity and were kept as they are here.";
            }

            if (answer.Stale.Count > 0)
            {
                text += "\nChanged on the server while pulling, check again: " + string.Join(", ", answer.Stale.Take(20));
            }

            if (warnings.Count > 0)
            {
                text += "\n" + string.Join("\n", warnings.Take(30));
            }

            return text;
        }

        public static async Task<string> PushAsync(AssetSyncSettings settings, CarSyncSession session, bool dryRun)
        {
            if (!session.Scan.CanSync)
            {
                throw new InvalidOperationException("Fix the id problems in Asset Sync before pushing.");
            }

            var items = session.Plan.Push.Select(CarSyncPlan.PushItem).ToList();
            var api = new CarSyncApi(settings);
            var results = new List<CarSyncPushResult>();
            for (var start = 0; start < items.Count; start += AssetPaths.MaxSyncItems)
            {
                var batch = items.Skip(start).Take(AssetPaths.MaxSyncItems).ToList();
                EditorUtility.DisplayProgressBar("Garage Sync", "Pushing " + (start + batch.Count) + " of " + items.Count, (float)start / Math.Max(1, items.Count));
                try
                {
                    var answer = await api.PushAsync(new JArray(batch), dryRun);
                    results.AddRange(answer?.Results ?? new List<CarSyncPushResult>());
                }
                finally
                {
                    EditorUtility.ClearProgressBar();
                }
            }

            var conflicts = results.Where(r => r.Conflicts != null && r.Conflicts.Count > 0).ToList();
            var skipped = results.Where(r => r.Skipped != null && r.Skipped.Count > 0).ToList();
            var text = (dryRun ? "Dry run, nothing saved: " : "Pushed: ") + string.Join(", ", results.GroupBy(r => r.Action ?? "?").Select(g => g.Count() + " " + g.Key)) + ".";
            if (results.Count == 0)
            {
                text = "Nothing to push.";
            }

            if (conflicts.Count > 0)
            {
                text += "\nBoth sides changed these fields; pick the winner in the console (" + CarSyncPlan.ConsolePath(session.Family) + "):\n" + string.Join("\n", conflicts.Take(20).Select(r => r.AssetId + ": " + string.Join(", ", r.Conflicts)));
            }

            if (skipped.Count > 0)
            {
                text += "\nOwned by the console, kept as on the server:\n" + string.Join("\n", skipped.Take(20).Select(r => r.AssetId + ": " + string.Join(", ", r.Skipped)));
            }

            if (session.Plan.PullFirst.Count > 0)
            {
                text += $"\n{session.Plan.PullFirst.Count} changed card(s) were not sent because the server has newer data; pull first.";
            }

            return text;
        }

        private static int CreateMissing(CarSyncSession session, List<string> warnings)
        {
            var ids = new HashSet<string>(session.Schema.Types.Where(t => string.IsNullOrEmpty(t.IdField)).Select(t => t.Type));
            var created = 0;
            foreach (var item in session.Pull.Items.Where(i => session.Local(i.AssetId, i.SourceGuid) == null))
            {
                var type = FindType(item.Type);
                if (type == null)
                {
                    warnings.Add(item.AssetId + ": the class " + item.Type + " is not in this project.");
                    continue;
                }

                var path = CarSyncPlan.AssetPath(item);
                if (File.Exists(path))
                {
                    warnings.Add(item.AssetId + ": " + path + " already exists with another id.");
                    continue;
                }

                EnsureFolder(Path.GetDirectoryName(path)?.Replace('\\', '/'));
                var asset = ScriptableObject.CreateInstance(type);
                asset.name = Path.GetFileNameWithoutExtension(path);
                AssetDatabase.CreateAsset(asset, path);
                if (ids.Contains(item.Type) && CarSyncPlan.IsUnityGuid(item.AssetId))
                {
                    AssetDatabase.SaveAssets();
                    var meta = path + ".meta";
                    File.WriteAllText(meta, CarSyncPlan.WithGuid(File.ReadAllText(meta), item.AssetId));
                    AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                }

                created++;
            }

            if (created > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            return created;
        }

        private static void EnsureFolder(string folder)
        {
            if (string.IsNullOrEmpty(folder) || AssetDatabase.IsValidFolder(folder))
            {
                return;
            }

            var parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
        }

        private static Type FindType(string fullName) =>
            AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType(fullName, false))
                .FirstOrDefault(t => t != null && typeof(ScriptableObject).IsAssignableFrom(t));
    }
}
