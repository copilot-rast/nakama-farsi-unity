using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

namespace PolicePatrol.Sdk.Editor
{
    public sealed class CarSyncWindow : EditorWindow
    {
        private const int Rows = 200;
        private static readonly string[] Families = { CarSyncFamilies.All, CarSyncFamilies.Car, CarSyncFamilies.Helicopter, CarSyncFamilies.Weapon, CarSyncFamilies.Story, CarSyncFamilies.POI, CarSyncFamilies.Dialogue, CarSyncFamilies.Environment, CarSyncFamilies.AI, CarSyncFamilies.Effects, CarSyncFamilies.UI, CarSyncFamilies.Core };
        private static readonly string[] FamilyLabels = { "All", "Cars", "Helicopters", "Weapons", "Story", "POI", "Dialogues", "Environment", "AI cars", "Effects", "UI", "Game settings" };

        [SerializeField]
        private string _family = CarSyncFamilies.Car;

        private AssetSyncSettings _settings;
        private CarSyncSession _session;
        private string _message;
        private MessageType _messageType;
        private bool _busy;
        private bool _dryRun;
        private bool _deletes = true;
        private bool _openPull = true;
        private bool _openConflicts = true;
        private bool _openPush = true;
        private bool _openOwners;
        private Vector2 _scroll;

        [MenuItem("Tools/PolicePatrol/Car Sync")]
        public static void Open() => OpenFor(CarSyncFamilies.Car);

        [MenuItem("Tools/PolicePatrol/Helicopter Sync")]
        public static void OpenHelicopters() => OpenFor(CarSyncFamilies.Helicopter);

        [MenuItem("Tools/PolicePatrol/Weapon Sync")]
        public static void OpenWeapons() => OpenFor(CarSyncFamilies.Weapon);

        [MenuItem("Tools/PolicePatrol/Story Sync")]
        public static void OpenStory() => OpenFor(CarSyncFamilies.Story);

        [MenuItem("Tools/PolicePatrol/POI Sync")]
        public static void OpenPOI() => OpenFor(CarSyncFamilies.POI);

        [MenuItem("Tools/PolicePatrol/Dialogue Sync")]
        public static void OpenDialogues() => OpenFor(CarSyncFamilies.Dialogue);

        [MenuItem("Tools/PolicePatrol/Environment Sync")]
        public static void OpenEnvironment() => OpenFor(CarSyncFamilies.Environment);

        [MenuItem("Tools/PolicePatrol/AI Car Sync")]
        public static void OpenAI() => OpenFor(CarSyncFamilies.AI);

        [MenuItem("Tools/PolicePatrol/Effects Sync")]
        public static void OpenEffects() => OpenFor(CarSyncFamilies.Effects);

        [MenuItem("Tools/PolicePatrol/UI Sync")]
        public static void OpenUI() => OpenFor(CarSyncFamilies.UI);

        [MenuItem("Tools/PolicePatrol/Core Sync")]
        public static void OpenCore() => OpenFor(CarSyncFamilies.Core);

        public static CarSyncWindow OpenFor(string family)
        {
            var window = GetWindow<CarSyncWindow>(CarSyncPlan.TitleOf(family));
            window.SetFamily(family);
            return window;
        }

        private void OnEnable()
        {
            _settings = AssetSyncSettings.Load();
            titleContent = new GUIContent(CarSyncPlan.TitleOf(_family));
        }

        private void SetFamily(string family)
        {
            family = family ?? CarSyncFamilies.All;
            if (_family != family)
            {
                _session = null;
                _message = null;
            }

            _family = family;
            titleContent = new GUIContent(CarSyncPlan.TitleOf(family));
            Repaint();
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUILayout.HelpBox("Cars, helicopters, weapons, their parts and slots, the story (chapters, levels, missions) points of interest, dialogues, weather, traffic, cutscenes and AI cars are edited in the console too. Pull takes the console changes into the cards here; Push sends your changes. Server, API key and folders come from Tools > PolicePatrol > Asset Sync.", MessageType.None);
            EditorGUILayout.LabelField("Server", string.IsNullOrWhiteSpace(_settings.ServerUrl) ? "not set" : _settings.ServerUrl);
            GUI.enabled = !_busy;
            var picked = GUILayout.Toolbar(Math.Max(0, Array.IndexOf(Families, _family)), FamilyLabels);
            GUI.enabled = true;
            if (Families[picked] != _family)
            {
                SetFamily(Families[picked]);
            }

            var missing = CarSyncPlan.MissingFolder(_family, _settings.Folders);
            if (missing != null)
            {
                EditorGUILayout.HelpBox((missing == CarSyncPlan.WeaponFolder ? "Weapon" : missing == CarSyncPlan.GunLookFolder ? "Gun look" : missing == CarSyncPlan.GunSoundFolder ? "Gun sound" : missing == CarSyncPlan.GunAimingFolder || missing == CarSyncPlan.GunSettingsFolder ? "Shooting behaviour" : missing == CarSyncPlan.AimConfigFolder ? "Aiming" : missing == CarSyncPlan.POIFolder ? "POI" : missing == CarSyncPlan.DialogueFolder ? "Dialogue" : missing == CarSyncPlan.WeatherFolder ? "Weather" : missing == CarSyncPlan.TrafficFolder ? "Traffic" : missing == CarSyncPlan.CutSceneFolder ? "Cutscene" : missing == CarSyncPlan.CameraFolder ? "Camera" : missing == CarSyncPlan.AICarFolder ? "AI car" : missing == CarSyncPlan.AIRoleFolder ? "AI role" : missing == CarSyncPlan.DriveFolder ? "Drive settings" : missing == CarSyncPlan.FreeRideFolder ? "Free ride" : missing == CarSyncPlan.VehicleSettingFolder ? "AI vehicle settings" : missing == CarSyncPlan.EffectsFolder ? "Effect" : missing == CarSyncPlan.AudioFolder ? "Sound" : missing == CarSyncPlan.DamageFolder ? "Damage" : missing == CarSyncPlan.UIFolder ? "UI Toolkit" : missing == CarSyncPlan.MapIconFolder ? "Map icon" : missing == CarSyncPlan.UICardFolder ? "UI card" : System.Array.IndexOf(CarSyncPlan.CoreFolders, missing) >= 0 ? "Game settings" : "Story") + " cards live in " + missing + ", which is not a sync folder yet.", MessageType.Warning);
                if (GUILayout.Button("Add " + missing + " to the sync folders"))
                {
                    _settings.Folders.Add(missing);
                    _settings.Save();
                }
            }

            GUI.enabled = !_busy;
            DrawActions();
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(_message))
            {
                EditorGUILayout.HelpBox(_message, _messageType);
            }

            if (_session != null)
            {
                var paths = new HashSet<string>(_session.Locals.Select(l => _session.Scan.Find(l.AssetId)?.Path).Where(p => p != null));
                var addressWarnings = _session.Scan.AddressWarnings.Where(w => paths.Any(p => w.StartsWith(p + ":", StringComparison.Ordinal))).ToList();
                if (addressWarnings.Count > 0)
                {
                    EditorGUILayout.HelpBox(AssetScanner.AddressWarningText(addressWarnings), MessageType.Warning);
                }

                DrawPull();
                DrawConflicts();
                DrawPush();
                DrawOwners();
            }

            EditorGUILayout.EndScrollView();
        }

        private void DrawActions()
        {
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Check server"))
            {
                Run(async () =>
                {
                    _session = await CarSyncRunner.CheckAsync(_settings, _family);
                    return Summary(_session);
                });
            }

            if (GUILayout.Button("Open Asset Sync settings"))
            {
                AssetSyncWindow.Open();
            }

            EditorGUILayout.EndHorizontal();
            if (_session == null)
            {
                return;
            }

            EditorGUILayout.BeginHorizontal();
            GUI.enabled = !_busy && (_session.Pull.Items.Count > 0 || _session.Pull.Deletes.Count > 0);
            if (GUILayout.Button("Pull " + _session.Pull.Items.Count + " card(s)"))
            {
                var ask = _deletes && _session.Pull.Deletes.Count > 0
                    ? EditorUtility.DisplayDialog(CarSyncPlan.TitleOf(_family), "Pull also deletes " + _session.Pull.Deletes.Count + " card(s) that were deleted in the console:\n" + string.Join("\n", _session.Pull.Deletes.Take(15).Select(d => d.Folder + "/" + d.Name)), "Pull and delete", "Cancel")
                    : true;
                if (ask)
                {
                    Run(async () =>
                    {
                        var text = await CarSyncRunner.PullAsync(_settings, _session, _deletes);
                        _session = await CarSyncRunner.CheckAsync(_settings, _family);
                        return text;
                    });
                }
            }

            GUI.enabled = !_busy && _session.Plan.Push.Count > 0;
            if (GUILayout.Button((_dryRun ? "Dry run " : "Push ") + _session.Plan.Push.Count + " card(s)"))
            {
                Run(async () =>
                {
                    var text = await CarSyncRunner.PushAsync(_settings, _session, _dryRun);
                    if (!_dryRun)
                    {
                        _session = await CarSyncRunner.CheckAsync(_settings, _family);
                    }

                    return text;
                });
            }

            GUI.enabled = !_busy;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            _dryRun = EditorGUILayout.ToggleLeft("Dry run (check without saving)", _dryRun);
            _deletes = EditorGUILayout.ToggleLeft("Apply console deletes", _deletes);
            EditorGUILayout.EndHorizontal();
        }

        private void DrawPull()
        {
            _openPull = EditorGUILayout.Foldout(_openPull, $"Newer on server ({_session.Pull.Items.Count}){(_session.Pull.More ? " and more" : string.Empty)}", true);
            if (!_openPull)
            {
                return;
            }

            EditorGUI.indentLevel++;
            foreach (var item in _session.Pull.Items.Take(Rows))
            {
                var tag = item.Create ? (item.WaitingUnity ? "new, needs model" : "new") : string.Join(", ", item.Fields.Take(8)) + (item.Fields.Count > 8 ? " …" : string.Empty);
                var hold = item.Hold.Count > 0 ? "  [conflict: " + string.Join(", ", item.Hold) + "]" : string.Empty;
                EditorGUILayout.LabelField(_session.ShortOf(item.Type) + "  " + (item.Name ?? item.AssetId), tag + hold);
            }

            foreach (var d in _session.Pull.Deletes.Take(Rows))
            {
                EditorGUILayout.LabelField(_session.ShortOf(d.Type) + "  " + (d.Name ?? d.AssetId), "deleted in the console");
            }

            EditorGUI.indentLevel--;
        }

        private void DrawConflicts()
        {
            _openConflicts = EditorGUILayout.Foldout(_openConflicts, $"Changed on both sides ({_session.Pull.Conflicts.Count})", true);
            if (!_openConflicts)
            {
                return;
            }

            EditorGUI.indentLevel++;
            if (_session.Pull.Conflicts.Count == 0)
            {
                EditorGUILayout.LabelField("No conflicts.");
            }

            foreach (var c in _session.Pull.Conflicts.Take(Rows))
            {
                EditorGUILayout.LabelField((c.Name ?? c.AssetId) + "." + c.Field, "console " + Short(c.Console) + "  ·  unity " + Short(c.Unity));
            }

            if (_session.Pull.Conflicts.Count > 0)
            {
                EditorGUILayout.HelpBox("Pick the winner of each field in the console: Game › Game assets › " + CarSyncPlan.ConsolePath(_family) + ". Pull skips these fields until then.", MessageType.Warning);
            }

            EditorGUI.indentLevel--;
        }

        private void DrawPush()
        {
            _openPush = EditorGUILayout.Foldout(_openPush, $"Changed here ({_session.Plan.Push.Count})", true);
            if (!_openPush)
            {
                return;
            }

            EditorGUI.indentLevel++;
            foreach (var local in _session.Plan.Push.Take(Rows))
            {
                EditorGUILayout.LabelField(_session.ShortOf(local.Type) + "  " + local.Name, local.AssetId);
            }

            if (_session.Plan.PullFirst.Count > 0)
            {
                EditorGUILayout.HelpBox(_session.Plan.PullFirst.Count + " changed card(s) also have newer data on the server. Pull first, then push.", MessageType.Info);
            }

            EditorGUI.indentLevel--;
        }

        private void DrawOwners()
        {
            var owners = _session.Pull.Owners ?? _session.Schema.Owners;
            _openOwners = EditorGUILayout.Foldout(_openOwners, $"Field owners (default: {_session.Pull.DefaultOwner ?? _session.Schema.DefaultOwner}, {owners.Count} custom)", true);
            if (!_openOwners)
            {
                return;
            }

            EditorGUI.indentLevel++;
            EditorGUILayout.LabelField("console: only the console changes it; Push keeps the server value.");
            EditorGUILayout.LabelField("unity: only Unity changes it; Pull keeps the value here.");
            EditorGUILayout.LabelField("both: either side; when both change it, the admin picks.");
            foreach (var pair in owners.OrderBy(p => p.Key).Take(Rows))
            {
                EditorGUILayout.LabelField(pair.Key, pair.Value);
            }

            EditorGUI.indentLevel--;
        }

        private async void Run(Func<Task<string>> work)
        {
            _settings = AssetSyncSettings.Load();
            var problem = _settings.Problem;
            if (problem != null)
            {
                Show(problem, MessageType.Warning);
                return;
            }

            _busy = true;
            Show("Working…", MessageType.None);
            try
            {
                Show(await work(), MessageType.Info);
            }
            catch (AssetSyncException error)
            {
                Show(error.Message, MessageType.Error);
            }
            catch (HttpRequestException error)
            {
                Show("Could not reach the server: " + error.Message, MessageType.Error);
            }
            catch (TaskCanceledException)
            {
                Show("The server did not answer in time.", MessageType.Error);
            }
            catch (InvalidOperationException error)
            {
                Show(error.Message, MessageType.Error);
            }
            finally
            {
                _busy = false;
                Repaint();
            }
        }

        private void Show(string message, MessageType type)
        {
            _message = message;
            _messageType = type;
            Repaint();
        }

        private static string Short(Newtonsoft.Json.Linq.JToken value)
        {
            var text = value == null ? "—" : value.ToString(Newtonsoft.Json.Formatting.None);
            return text.Length > 40 ? text.Substring(0, 40) + "…" : text;
        }

        private static string Summary(CarSyncSession session) =>
            $"{session.Locals.Count} {CarSyncPlan.NounOf(session.Family)} card(s) here. Newer on server: {session.Pull.Items.Count}. Deleted in the console: {session.Pull.Deletes.Count}. Conflicts: {session.Pull.Conflicts.Count}. Changed here: {session.Plan.Push.Count}. Same: {session.Plan.Same.Count}.";
    }
}
