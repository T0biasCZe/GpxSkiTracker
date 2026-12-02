using System.IO.IsolatedStorage;

namespace GpxSkiTracker
{
    /// <summary>Small display settings of the new UI (the accelerometer settings live in <c>AccelSettingsStore</c>).</summary>
    public static class AppSettings
    {
        public const string MapStyleWinter = "winter";
        public const string MapStyleTourist = "tourist";
        private const string MapStyleKey = "map.style";

        private const string DemoKey = "demo.imported";

        /// <summary>The demo days were offered once (they are imported on the first start when the diary is empty).</summary>
        public static bool DemoImported
        {
            get
            {
                try
                {
                    bool value;
                    return IsolatedStorageSettings.ApplicationSettings.TryGetValue(DemoKey, out value) && value;
                }
                catch { return false; }
            }
            set
            {
                try
                {
                    IsolatedStorageSettings.ApplicationSettings[DemoKey] = value;
                    IsolatedStorageSettings.ApplicationSettings.Save();
                }
                catch { }
            }
        }

        /// <summary>Choices of the GPS sampling interval for the modes that do not need every second (s).</summary>
        public static readonly int[] GpsIntervals = { 1, 2, 5, 15, 60 };
        private const string GpsIntervalKey = "gps.interval";

        /// <summary>How often the GPS is read and saved in Hike, Walk and GPS tracking modes (seconds, default 1). Skiing always uses 1 s.</summary>
        public static int GpsIntervalSeconds
        {
            get
            {
                try
                {
                    int value;
                    if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(GpsIntervalKey, out value) && System.Array.IndexOf(GpsIntervals, value) >= 0)
                    {
                        return value;
                    }
                }
                catch { }
                return 1;
            }
            set
            {
                try
                {
                    IsolatedStorageSettings.ApplicationSettings[GpsIntervalKey] = System.Array.IndexOf(GpsIntervals, value) >= 0 ? value : 1;
                    IsolatedStorageSettings.ApplicationSettings.Save();
                }
                catch { }
            }
        }

        public const string AnalyzerNew = "v2";
        public const string AnalyzerOld = "v1";
        private const string AnalyzerKey = "analyzer";

        /// <summary>Analyzer of the ski runs: "v2" (default, knows lifts, queues and pistes) or "v1" (the old one, for comparison).</summary>
        public static string Analyzer
        {
            get
            {
                try
                {
                    string value;
                    if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(AnalyzerKey, out value) && value == AnalyzerOld)
                    {
                        return AnalyzerOld;
                    }
                }
                catch { }
                return AnalyzerNew;
            }
            set
            {
                try
                {
                    IsolatedStorageSettings.ApplicationSettings[AnalyzerKey] = value == AnalyzerOld ? AnalyzerOld : AnalyzerNew;
                    IsolatedStorageSettings.ApplicationSettings.Save();
                }
                catch { }
            }
        }

        /// <summary>Map style of the Záznam and Detail pages: "winter" (default) or "tourist".</summary>
        public static string MapStyle
        {
            get
            {
                try
                {
                    string value;
                    if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(MapStyleKey, out value) && value == MapStyleTourist)
                    {
                        return MapStyleTourist;
                    }
                }
                catch { }
                return MapStyleWinter;
            }
            set
            {
                try
                {
                    IsolatedStorageSettings.ApplicationSettings[MapStyleKey] = value == MapStyleTourist ? MapStyleTourist : MapStyleWinter;
                    IsolatedStorageSettings.ApplicationSettings.Save();
                }
                catch { }
            }
        }
    }
}
