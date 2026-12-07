namespace PolicePatrol.Sdk.Analytics
{
    public enum DrivingSurface
    {
        Road,
        Offroad,
    }

    public enum DayPeriod
    {
        Day,
        Night,
    }

    public enum WeatherGroup
    {
        Snow,
        Rain,
        Clear,
    }

    public static class PolicePatrolEnvironment
    {
        public const string Road = "road";
        public const string Offroad = "offroad";
        public const string Day = "day";
        public const string Night = "night";
        public const string Snow = "snow";
        public const string Rain = "rain";
        public const string Clear = "clear";

        public static string ValueOf(DrivingSurface surface) => surface == DrivingSurface.Road ? Road : Offroad;

        public static string ValueOf(DayPeriod period) => period == DayPeriod.Day ? Day : Night;

        public static string ValueOf(WeatherGroup weather) => weather switch
        {
            WeatherGroup.Snow => Snow,
            WeatherGroup.Rain => Rain,
            _ => Clear,
        };
    }
}
