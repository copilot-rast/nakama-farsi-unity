namespace GuideCheck.Section15
{
    using System;
    using PolicePatrol.Sdk;
    using PolicePatrol.Sdk.Settings;
    using UnityEngine;

    public sealed class LocalSettings
    {
        public string Quality = SettingsQuality.Medium;
        public int DialogueVolume = 100;
        public int MusicVolume = 100;
        public int EffectsVolume = 100;
        public int SirenVolume = 100;
        public string Steering = SettingsSteering.Buttons;
        public string HelicopterControls = SettingsHelicopterControls.Basic;
        public int ControlOpacity = 100;
        public bool ShowVehicleExtras;
        public bool ShowCameraButton = true;
        public bool PatrolWeather = true;
        public bool SlowMotionScenes = true;

        public SettingsChanges All() => new SettingsChanges
        {
            Quality = Quality,
            DialogueVolume = DialogueVolume,
            MusicVolume = MusicVolume,
            EffectsVolume = EffectsVolume,
            SirenVolume = SirenVolume,
            Steering = Steering,
            HelicopterControls = HelicopterControls,
            ControlOpacity = ControlOpacity,
            ShowVehicleExtras = ShowVehicleExtras,
            ShowCameraButton = ShowCameraButton,
            PatrolWeather = PatrolWeather,
            SlowMotionScenes = SlowMotionScenes,
        };

        public void Apply(SettingsValues s)
        {
            Quality = s.Quality ?? Quality;
            DialogueVolume = s.DialogueVolume ?? DialogueVolume;
            MusicVolume = s.MusicVolume ?? MusicVolume;
            EffectsVolume = s.EffectsVolume ?? EffectsVolume;
            SirenVolume = s.SirenVolume ?? SirenVolume;
            Steering = s.Steering ?? Steering;
            HelicopterControls = s.HelicopterControls ?? HelicopterControls;
            ControlOpacity = s.ControlOpacity ?? ControlOpacity;
            ShowVehicleExtras = s.ShowVehicleExtras ?? ShowVehicleExtras;
            ShowCameraButton = s.ShowCameraButton ?? ShowCameraButton;
            PatrolWeather = s.PatrolWeather ?? PatrolWeather;
            SlowMotionScenes = s.SlowMotionScenes ?? SlowMotionScenes;
        }
    }

    public sealed class SettingsSync
    {
        private readonly LocalSettings _local = new LocalSettings();
        private long _revision;
        private SettingsChanges _pending;

        public void Start()
        {
            SettingsProvider.Get(r =>
            {
                if (!r.IsSuccess)
                {
                    Debug.LogWarning("keep local values, retry later: " + r.Error.Code);
                    return;
                }

                if (!r.Data.Exists)
                {
                    SettingsProvider.Save(new SettingsSaveRequest(0, _local.All()), Saved);
                    return;
                }

                Take(r.Data);
            });
        }

        public void OnBack(bool musicMuted, bool hideCamera)
        {
            _pending = new SettingsChanges();
            if (musicMuted)
            {
                _pending.MusicVolume = 0;
            }

            if (hideCamera)
            {
                _pending.ShowCameraButton = false;
            }

            if (_pending.IsEmpty)
            {
                return;
            }

            SettingsProvider.Save(new SettingsSaveRequest(_revision, _pending), Saved);
        }

        public void ResetAll() => SettingsProvider.Save(new SettingsSaveRequest(_revision, SettingsChanges.Defaults()), Saved);

        private void Saved(ApiResult<SettingsSnapshot> r)
        {
            if (r.IsSuccess)
            {
                _pending = null;
                Take(r.Data);
                return;
            }

            if (SettingsProvider.IsConflict(r.Error))
            {
                Take(SettingsProvider.Latest(r.Error));
                if (_pending != null && !_pending.IsEmpty)
                {
                    SettingsProvider.Save(new SettingsSaveRequest(_revision, _pending), Saved);
                }

                return;
            }

            if (SettingsProvider.IsValidation(r.Error))
            {
                Debug.LogError("bad value in " + r.Error.Field + ": " + r.Error.Code);
                _pending = null;
                return;
            }

            if (SettingsProvider.IsSessionExpired(r.Error) || SettingsProvider.IsRetryable(r.Error))
            {
                var wait = TimeSpan.FromSeconds(r.Error.RetryAfterSeconds ?? 5);
                Debug.Log("keep the edit and send it again after " + wait.TotalSeconds + " s");
            }
        }

        private void Take(SettingsSnapshot s)
        {
            if (s == null)
            {
                return;
            }

            _revision = s.Revision;
            if (s.Settings != null)
            {
                _local.Apply(s.Settings);
            }
        }
    }

    public static class Walkthrough
    {
        public static void Run()
        {
            SettingsProvider.Get(empty =>
            {
                if (!empty.IsSuccess || empty.Data.Exists)
                {
                    return;
                }

                var first = new SettingsChanges
                {
                    Quality = SettingsQuality.High,
                    DialogueVolume = 80,
                    MusicVolume = 60,
                    EffectsVolume = 100,
                    SirenVolume = 40,
                    Steering = SettingsSteering.Buttons,
                    HelicopterControls = SettingsHelicopterControls.Advanced,
                    ControlOpacity = 90,
                    ShowVehicleExtras = true,
                    ShowCameraButton = true,
                    PatrolWeather = true,
                    SlowMotionScenes = false,
                };

                SettingsProvider.Save(new SettingsSaveRequest(0, first), created =>
                {
                    Debug.Log("created revision " + created.Data.Revision);

                    var edit = new SettingsChanges { MusicVolume = 0, ShowCameraButton = false };
                    SettingsProvider.Save(new SettingsSaveRequest(created.Data.Revision, edit), patched =>
                    {
                        Debug.Log("patched revision " + patched.Data.Revision);

                        SettingsProvider.Get(back =>
                        {
                            var s = back.Data.Settings;
                            Debug.Log(back.Data.Revision + " " + s.Quality + " music " + s.MusicVolume + " camera " + s.ShowCameraButton);

                            var stale = new SettingsChanges { MusicVolume = 30 };
                            SettingsProvider.Save(new SettingsSaveRequest(1, stale), late =>
                            {
                                if (!late.IsSuccess && SettingsProvider.IsConflict(late.Error))
                                {
                                    var latest = SettingsProvider.Latest(late.Error);
                                    Debug.Log("conflict, server has revision " + latest.Revision);
                                }
                            });
                        });
                    });
                });
            });
        }
    }
}
