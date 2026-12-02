using System.IO.IsolatedStorage;

namespace GpxSkiTracker
{
    /// <summary>What a recording is for (docs\ui\UI-PLAN.md, 3.8). It only changes display and analysis, never the raw data. The numbers are stored, do not change them.</summary>
    public enum RecordingMode
    {
        /// <summary>Downhill skiing: GPS recording with analysis of runs, lifts and resorts.</summary>
        Ski = 0,

        /// <summary>Plain track logger: distance, time, altitude, no run analysis.</summary>
        Logger = 1,

        /// <summary>Ski touring: climbs on foot and runs, analysed like skiing but without lifts being expected.</summary>
        SkiTouring = 2,

        /// <summary>Hiking: logger numbers, own name and icon.</summary>
        Hike = 3,

        /// <summary>Walking: logger numbers, own name and icon.</summary>
        Walk = 4
    }

    public static class RecordingModes
    {
        /// <summary>The modes in the order of the picker.</summary>
        public static readonly RecordingMode[] All =
        {
            RecordingMode.Ski, RecordingMode.SkiTouring, RecordingMode.Hike, RecordingMode.Walk, RecordingMode.Logger
        };

        /// <summary>Modes that show runs and vertical and are analysed.</summary>
        public static bool UsesRunAnalysis(RecordingMode mode)
        {
            return mode == RecordingMode.Ski || mode == RecordingMode.SkiTouring;
        }

        /// <summary>The GPS sampling interval of a mode in seconds: skiing (the analysis needs 1 Hz) is fixed, the others follow the setting.</summary>
        public static int GpsIntervalSeconds(RecordingMode mode)
        {
            return UsesRunAnalysis(mode) ? 1 : AppSettings.GpsIntervalSeconds;
        }

        public static string Title(RecordingMode mode)
        {
            switch (mode)
            {
                case RecordingMode.Ski: return "lyžování";
                case RecordingMode.SkiTouring: return "skialpy";
                case RecordingMode.Hike: return "turistika";
                case RecordingMode.Walk: return "chůze";
                default: return "GPS záznam";
            }
        }

        public static string IconPath(RecordingMode mode)
        {
            switch (mode)
            {
                case RecordingMode.Ski: return "Assets/Modes/ski.png";
                case RecordingMode.SkiTouring: return "Assets/Modes/skialps.png";
                case RecordingMode.Hike: return "Assets/Modes/hike.png";
                case RecordingMode.Walk: return "Assets/Modes/walk.png";
                default: return "Assets/Modes/gps.png";
            }
        }
    }

    /// <summary>Remembers the last used mode (the picker starts on it; the first run is Ski).</summary>
    public static class RecordingModeStore
    {
        private const string Key = "recording.mode";

        public static RecordingMode Load()
        {
            try
            {
                int value;
                if (IsolatedStorageSettings.ApplicationSettings.TryGetValue(Key, out value) && value >= 0 && value <= 4)
                {
                    return (RecordingMode)value;
                }
            }
            catch { }
            return RecordingMode.Ski;
        }

        public static void Save(RecordingMode mode)
        {
            try
            {
                IsolatedStorageSettings.ApplicationSettings[Key] = (int)mode;
                IsolatedStorageSettings.ApplicationSettings.Save();
            }
            catch { }
        }
    }
}
