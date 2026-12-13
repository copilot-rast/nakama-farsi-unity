using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace PolicePatrol.Sdk.Settings
{
    public sealed class SettingsChanges
    {
        public string Quality { get; set; }

        public int? DialogueVolume { get; set; }

        public int? MusicVolume { get; set; }

        public int? EffectsVolume { get; set; }

        public int? SirenVolume { get; set; }

        public string Steering { get; set; }

        public string HelicopterControls { get; set; }

        public int? ControlOpacity { get; set; }

        public bool? ShowVehicleExtras { get; set; }

        public bool? ShowCameraButton { get; set; }

        public bool? PatrolWeather { get; set; }

        public bool? SlowMotionScenes { get; set; }

        public Dictionary<string, JToken> Extra { get; } = new Dictionary<string, JToken>(StringComparer.Ordinal);

        public bool IsEmpty => ToJson().Count == 0;

        public static SettingsChanges Defaults() => new SettingsChanges
        {
            Quality = SettingsQuality.Medium,
            DialogueVolume = 100,
            MusicVolume = 100,
            EffectsVolume = 100,
            SirenVolume = 100,
            Steering = SettingsSteering.Buttons,
            HelicopterControls = SettingsHelicopterControls.Basic,
            ControlOpacity = 100,
            ShowVehicleExtras = false,
            ShowCameraButton = true,
            PatrolWeather = true,
            SlowMotionScenes = true,
        };

        public static SettingsChanges From(SettingsValues s)
        {
            var c = new SettingsChanges();
            if (s == null)
            {
                return c;
            }

            c.Quality = s.Quality;
            c.DialogueVolume = s.DialogueVolume;
            c.MusicVolume = s.MusicVolume;
            c.EffectsVolume = s.EffectsVolume;
            c.SirenVolume = s.SirenVolume;
            c.Steering = s.Steering;
            c.HelicopterControls = s.HelicopterControls;
            c.ControlOpacity = s.ControlOpacity;
            c.ShowVehicleExtras = s.ShowVehicleExtras;
            c.ShowCameraButton = s.ShowCameraButton;
            c.PatrolWeather = s.PatrolWeather;
            c.SlowMotionScenes = s.SlowMotionScenes;
            return c;
        }

        public JObject ToJson()
        {
            var o = new JObject();
            void Text(string key, string value)
            {
                if (value != null)
                {
                    o[key] = value;
                }
            }

            void Int(string key, int? value)
            {
                if (value.HasValue)
                {
                    o[key] = value.Value;
                }
            }

            void Flag(string key, bool? value)
            {
                if (value.HasValue)
                {
                    o[key] = value.Value;
                }
            }

            Text(SettingsKeys.Quality, Quality);
            Int(SettingsKeys.DialogueVolume, DialogueVolume);
            Int(SettingsKeys.MusicVolume, MusicVolume);
            Int(SettingsKeys.EffectsVolume, EffectsVolume);
            Int(SettingsKeys.SirenVolume, SirenVolume);
            Text(SettingsKeys.Steering, Steering);
            Text(SettingsKeys.HelicopterControls, HelicopterControls);
            Int(SettingsKeys.ControlOpacity, ControlOpacity);
            Flag(SettingsKeys.ShowVehicleExtras, ShowVehicleExtras);
            Flag(SettingsKeys.ShowCameraButton, ShowCameraButton);
            Flag(SettingsKeys.PatrolWeather, PatrolWeather);
            Flag(SettingsKeys.SlowMotionScenes, SlowMotionScenes);
            foreach (var p in Extra)
            {
                if (p.Value != null && p.Value.Type != JTokenType.Null && Array.IndexOf(SettingsKeys.All, p.Key) < 0)
                {
                    o[p.Key] = p.Value.DeepClone();
                }
            }

            return o;
        }
    }

    public sealed class SettingsSaveRequest
    {
        public SettingsSaveRequest()
        {
        }

        public SettingsSaveRequest(long expectedRevision, SettingsChanges changes)
        {
            ExpectedRevision = expectedRevision;
            Changes = changes;
        }

        public long ExpectedRevision { get; set; }

        public SettingsChanges Changes { get; set; } = new SettingsChanges();

        public JObject ToJson() => new JObject
        {
            ["expectedRevision"] = ExpectedRevision,
            ["changes"] = (Changes ?? new SettingsChanges()).ToJson(),
        };
    }
}
