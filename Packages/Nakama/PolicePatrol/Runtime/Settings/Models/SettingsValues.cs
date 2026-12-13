using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Settings
{
    public sealed class SettingsValues
    {
        private readonly JObject _raw;

        public SettingsValues(JObject raw)
        {
            _raw = raw ?? new JObject();
            var extra = new Dictionary<string, JToken>(StringComparer.Ordinal);
            foreach (var p in _raw.Properties())
            {
                if (Array.IndexOf(SettingsKeys.All, p.Name) < 0)
                {
                    extra[p.Name] = p.Value.DeepClone();
                }
            }

            Extra = extra;
        }

        public string Quality => Str(SettingsKeys.Quality);

        public int? DialogueVolume => Int(SettingsKeys.DialogueVolume);

        public int? MusicVolume => Int(SettingsKeys.MusicVolume);

        public int? EffectsVolume => Int(SettingsKeys.EffectsVolume);

        public int? SirenVolume => Int(SettingsKeys.SirenVolume);

        public string Steering => Str(SettingsKeys.Steering);

        public string HelicopterControls => Str(SettingsKeys.HelicopterControls);

        public int? ControlOpacity => Int(SettingsKeys.ControlOpacity);

        public bool? ShowVehicleExtras => Bool(SettingsKeys.ShowVehicleExtras);

        public bool? ShowCameraButton => Bool(SettingsKeys.ShowCameraButton);

        public bool? PatrolWeather => Bool(SettingsKeys.PatrolWeather);

        public bool? SlowMotionScenes => Bool(SettingsKeys.SlowMotionScenes);

        public IReadOnlyDictionary<string, JToken> Extra { get; }

        public bool Has(string key) => _raw.TryGetValue(key, out var v) && v.Type != JTokenType.Null;

        public JToken Get(string key) => _raw.TryGetValue(key, out var v) ? v.DeepClone() : null;

        public JObject ToJson() => (JObject)_raw.DeepClone();

        private string Str(string key) => _raw.TryGetValue(key, out var v) && v.Type == JTokenType.String ? (string)v : null;

        private int? Int(string key) => _raw.TryGetValue(key, out var v) && v.Type == JTokenType.Integer ? (int?)(int)(long)v : null;

        private bool? Bool(string key) => _raw.TryGetValue(key, out var v) && v.Type == JTokenType.Boolean ? (bool?)(bool)v : null;
    }

    public sealed class SettingsSnapshot
    {
        public SettingsSnapshot(long revision, SettingsValues settings)
        {
            Revision = revision;
            Settings = settings;
        }

        public long Revision { get; }

        public SettingsValues Settings { get; }

        public bool Exists => Settings != null;

        public DateTimeOffset ReceivedAt { get; init; } = DateTimeOffset.UtcNow;
    }
}
