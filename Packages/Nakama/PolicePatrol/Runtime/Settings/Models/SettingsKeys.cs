namespace PolicePatrol.Sdk.Settings
{
    public static class SettingsKeys
    {
        public const string Quality = "quality";
        public const string DialogueVolume = "dialogueVolume";
        public const string MusicVolume = "musicVolume";
        public const string EffectsVolume = "effectsVolume";
        public const string SirenVolume = "sirenVolume";
        public const string Steering = "steering";
        public const string HelicopterControls = "helicopterControls";
        public const string ControlOpacity = "controlOpacity";
        public const string ShowVehicleExtras = "showVehicleExtras";
        public const string ShowCameraButton = "showCameraButton";
        public const string PatrolWeather = "patrolWeather";
        public const string SlowMotionScenes = "slowMotionScenes";

        public static readonly string[] All =
        {
            Quality, DialogueVolume, MusicVolume, EffectsVolume, SirenVolume, Steering,
            HelicopterControls, ControlOpacity, ShowVehicleExtras, ShowCameraButton, PatrolWeather, SlowMotionScenes,
        };
    }

    public static class SettingsQuality
    {
        public const string Low = "low";
        public const string Medium = "medium";
        public const string High = "high";
        public const string Ultra = "ultra";
    }

    public static class SettingsSteering
    {
        public const string Buttons = "buttons";
        public const string Wheel = "wheel";
    }

    public static class SettingsHelicopterControls
    {
        public const string Basic = "basic";
        public const string Advanced = "advanced";
    }

    public static class SettingsErrorCodes
    {
        public const string SyncOff = "PREFS_SYNC_OFF";
        public const string RevisionConflict = "PREFS_REVISION_CONFLICT";
        public const string RevisionRequired = "PREFS_REVISION_REQUIRED";
        public const string InvalidRevision = "PREFS_INVALID_REVISION";
        public const string ChangesRequired = "PREFS_CHANGES_REQUIRED";
        public const string NullValue = "PREFS_NULL_VALUE";
        public const string InvalidType = "PREFS_INVALID_TYPE";
        public const string InvalidValue = "PREFS_INVALID_VALUE";
        public const string OutOfRange = "PREFS_OUT_OF_RANGE";
        public const string UnknownField = "PREFS_UNKNOWN_FIELD";
        public const string FieldMissing = "PREFS_FIELD_MISSING";
        public const string TooLarge = "PREFS_TOO_LARGE";
        public const string SessionExpired = "UNAUTHORIZED";
        public const string NetworkError = ApiError.NetworkErrorCode;
        public const string InvalidResponse = ApiError.InvalidResponseCode;
    }
}
