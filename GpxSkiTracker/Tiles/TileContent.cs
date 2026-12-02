using System;
using System.Globalization;
using System.Linq;
using System.Text;
using GpxSkiTracker.Analysis.V2;
using GpxSkiTracker.ViewModels;

namespace GpxSkiTracker.Tiles
{
    public enum TileState
    {
        /// <summary>Nothing is recorded: the tile goes back to the default look.</summary>
        Idle,
        Recording,
        Paused,
        /// <summary>Stopped and waiting for save / discard.</summary>
        PendingSave
    }

    /// <summary>The picture next to the text on the front of the tile.</summary>
    public enum TileArt
    {
        None,
        SkiMii,
        HikeMii,
        Pin,
        PinGray,
        Pause
    }

    /// <summary>What the recording looks like right now (numbers for the tile). Filled by the view model.</summary>
    public sealed class TileInput
    {
        public RecordingMode Mode;
        public TileState State;
        /// <summary>Recording, but no fix for a long time (3 x the GPS interval, at least a minute).</summary>
        public bool NoSignal;
        public double SecondsSinceFix;
        public double DistanceMeters;
        public TimeSpan Elapsed;
        public TimeSpan ActiveTime;
        public double AscentMeters;
        public double DescentMeters;
        public double? AltitudeNow;
        public double MaxSpeedMetersPerSecond;
        public int Runs;
        public double VerticalMeters;
        public int Points;
        public double? AccuracyMeters;
        public int GpsIntervalSeconds;
        public string LastFixLocalTime;
        public string ResortName;
        /// <summary>What the skier is doing now (ski and skialps, from the live detector); null or Unknown when not known.</summary>
        public LiveState Live;
        /// <summary>Altitudes of the recording, evenly spread over its time (about 48 values), for the profile of skialps; null when not known.</summary>
        public double[] Profile;
    }

    /// <summary>The texts and the picture of the tile. Front (drawn): Main, Sub1, Sub2 and Art; system text: Title, Count, BackTitle, BackContent.</summary>
    public sealed class TileModel
    {
        public TileState State;
        public TileArt Art;
        public string Main = "";
        public string Sub1 = "";
        public string Sub2 = "";
        public string Title = "";
        public int Count;
        public string BackTitle = "";
        public string BackContent = "";
        /// <summary>One short line for the lock screen.</summary>
        public string LockText = "";
        /// <summary>0..1 progress bar on the front (the lift ride), -1 none.</summary>
        public double Progress = -1;
        /// <summary>Altitude profile 0..1 (0 = lowest, 1 = highest) drawn along the bottom of the front; null none.</summary>
        public double[] Profile;
        /// <summary>The live state of the skier (kind and lift): a change of it updates the tile at once.</summary>
        public string LiveKey = "";

        /// <summary>State, mode and picture: when this changes the tile is updated at once, otherwise at most once a minute.</summary>
        public string StructureKey { get { return State + "|" + Art + "|" + Title + "|" + LiveKey; } }

        private string ProfileKey()
        {
            if (Profile == null) return "";
            var sb = new StringBuilder();
            foreach (var v in Profile) sb.Append((int)Math.Round(v * 40)).Append(',');
            return sb.ToString();
        }

        public string Key
        {
            get { return string.Join("\u001f", new[] { State.ToString(), Art.ToString(), Main, Sub1, Sub2, Title, Count.ToString(CultureInfo.InvariantCulture), BackTitle, BackContent, LockText, Progress.ToString("0", CultureInfo.InvariantCulture), ProfileKey() }); }
        }
    }

    /// <summary>Pure logic: the recording numbers become the tile (docs\ui\LIVE-TILE-PLAN.md, chapter 13). No UI, no Silverlight.</summary>
    public static class TileContent
    {
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");

        public static TileModel Build(TileInput i)
        {
            var model = new TileModel { State = i.State, Title = RecordingModes.Title(i.Mode), Count = 0 };
            if (i.State == TileState.Idle)
            {
                return model;
            }

            var summary = Summary(i);
            FillBack(model, i);
            model.LockText = LockLine(i, summary);

            if (i.State == TileState.PendingSave)
            {
                model.Art = TileArt.Pause;
                model.Main = "uložit?";
                model.Sub1 = "záznam čeká";
                model.Sub2 = summary;
                return model;
            }

            if (i.State == TileState.Paused)
            {
                model.Art = TileArt.Pause;
                model.Main = "pauza";
                model.Sub1 = summary;
                model.Sub2 = Elapsed(i.Elapsed);
                return model;
            }

            if (i.NoSignal)
            {
                model.Art = TileArt.PinGray;
                model.Main = "bez GPS";
                model.Sub1 = Minutes(i.SecondsSinceFix);
                model.Sub2 = summary;
                return model;
            }

            if (i.Mode == RecordingMode.SkiTouring) model.Profile = NormalizeProfile(i.Profile);
            if (i.Live != null && i.Live.Kind != LiveKind.Unknown && RecordingModes.UsesRunAnalysis(i.Mode) && FillLive(model, i))
            {
                return model;
            }

            switch (i.Mode)
            {
                case RecordingMode.Ski:
                    model.Art = TileArt.SkiMii;
                    model.Main = Meters(i.VerticalMeters);
                    model.Sub1 = "vertikála";
                    model.Sub2 = i.Runs + " " + Plural(i.Runs, "jízda", "jízdy", "jízd");
                    model.Count = Math.Min(99, i.Runs);
                    break;
                case RecordingMode.SkiTouring:
                    model.Art = TileArt.SkiMii;
                    model.Main = "▲ " + Meters(i.AscentMeters);
                    model.Sub1 = i.AltitudeNow.HasValue ? Meters(i.AltitudeNow.Value) + " n. m." : Elapsed(i.Elapsed);
                    model.Sub2 = Elapsed(i.Elapsed);
                    break;
                case RecordingMode.Hike:
                    model.Art = TileArt.HikeMii;
                    model.Main = Km(i.DistanceMeters);
                    model.Sub1 = Elapsed(i.Elapsed);
                    model.Sub2 = "▲ " + Meters(i.AscentMeters);
                    break;
                case RecordingMode.Walk:
                    model.Art = TileArt.None;
                    model.Main = Km(i.DistanceMeters);
                    model.Sub1 = Elapsed(i.Elapsed);
                    model.Sub2 = Pace(i);
                    break;
                default:   // plain GPS recording
                    model.Art = TileArt.Pin;
                    model.Main = "záznam";
                    model.Sub1 = Elapsed(i.Elapsed);
                    model.Sub2 = i.Points + " " + Plural(i.Points, "bod", "body", "bodů");
                    break;
            }

            return model;
        }

        /// <summary>Front of the tile by the live state: what is going on, big (plan L3 for skiing, S1 for skialps).</summary>
        private static bool FillLive(TileModel m, TileInput i)
        {
            var l = i.Live;
            var touring = i.Mode == RecordingMode.SkiTouring;
            m.Art = TileArt.SkiMii;
            m.LiveKey = l.Kind + "|" + l.LiftName;
            if (i.Mode == RecordingMode.Ski) m.Count = Math.Min(99, i.Runs);
            var speed = Math.Round(l.SpeedKmh).ToString("0", Cs) + " km/h";
            switch (l.Kind)
            {
                case LiveKind.Lift:
                    m.Main = string.IsNullOrEmpty(l.LiftName) ? (touring ? "lanovka" : "výjezd") : l.LiftName;
                    m.Sub1 = string.IsNullOrEmpty(l.LiftName) ? speed : "výjezd";
                    if (l.Progress >= 0)
                    {
                        m.Progress = l.Progress;
                        m.Sub2 = Math.Round(l.Progress * 100).ToString("0", Cs) + " %";
                    }
                    return true;
                case LiveKind.Queue:
                    m.Main = "fronta";
                    m.Sub1 = l.LiftName ?? "";
                    m.Sub2 = Waiting(l.SinceSeconds);
                    return true;
                case LiveKind.TopStop:
                    m.Main = "nahoře";
                    m.Sub1 = l.LiftName ?? "";
                    return true;
                case LiveKind.Run:
                    m.Main = !string.IsNullOrEmpty(l.RunName) ? l.RunName : (touring ? "sjezd" : "jízda");
                    m.Sub1 = speed;
                    if (!touring) m.Sub2 = "jízda " + (i.Runs + 1);
                    else if (i.AltitudeNow.HasValue) m.Sub2 = Meters(i.AltitudeNow.Value) + " n. m.";
                    return true;
                case LiveKind.Climb:
                    m.Main = "výstup";
                    m.Sub1 = Math.Round(l.ClimbRatePerHour / 10) * 10 + " m/h";
                    if (i.AltitudeNow.HasValue) m.Sub2 = Meters(i.AltitudeNow.Value) + " n. m.";
                    return true;
                case LiveKind.Rest:
                    m.Main = "stání";
                    m.Sub1 = Waiting(l.SinceSeconds);
                    if (touring && i.AltitudeNow.HasValue) m.Sub2 = Meters(i.AltitudeNow.Value) + " n. m.";
                    return true;
                case LiveKind.Transfer:
                    m.Main = "přesun";
                    m.Sub1 = speed;
                    if (touring && i.AltitudeNow.HasValue) m.Sub2 = Meters(i.AltitudeNow.Value) + " n. m.";
                    return true;
            }

            return false;
        }

        /// <summary>The altitudes scaled to 0..1 (at least 20 m of range, so a flat day is not blown up); null when there are too few.</summary>
        private static double[] NormalizeProfile(double[] altitudes)
        {
            if (altitudes == null || altitudes.Length < 5) return null;
            var min = altitudes.Min();
            var max = altitudes.Max();
            var range = Math.Max(20, max - min);
            return altitudes.Select(a => (a - min) / range).ToArray();
        }

        private static string Waiting(double seconds)
        {
            var s = (int)Math.Max(0, seconds);
            return (s / 60).ToString(Cs) + ":" + (s % 60).ToString("00", Cs);
        }

        /// <summary>One short line about what the skier is doing (lock screen, the chip on the Záznam page). Empty when unknown.</summary>
        public static string LiveLine(LiveState l)
        {
            if (l == null) return "";
            var speed = Math.Round(l.SpeedKmh).ToString("0", Cs) + " km/h";
            switch (l.Kind)
            {
                case LiveKind.Lift:
                    if (string.IsNullOrEmpty(l.LiftName)) return "výjezd";
                    return l.LiftName + (l.Progress >= 0 ? " · " + Math.Round(l.Progress * 100).ToString("0", Cs) + " %" : "");
                case LiveKind.Queue: return "fronta" + (string.IsNullOrEmpty(l.LiftName) ? "" : " · " + l.LiftName);
                case LiveKind.TopStop: return "nahoře" + (string.IsNullOrEmpty(l.LiftName) ? "" : " · " + l.LiftName);
                case LiveKind.Run: return (string.IsNullOrEmpty(l.RunName) ? "jízda" : l.RunName) + " · " + speed;
                case LiveKind.Climb: return "výstup · " + Math.Round(l.ClimbRatePerHour / 10) * 10 + " m/h";
                case LiveKind.Rest: return "stání · " + Waiting(l.SinceSeconds);
                case LiveKind.Transfer: return "přesun · " + speed;
                default: return "";
            }
        }

        private static string LockLine(TileInput i, string summary)
        {
            if (i.State == TileState.PendingSave) return "uložit záznam?";
            if (i.State == TileState.Paused) return "pauza · " + summary;
            if (i.NoSignal) return "bez GPS · " + Minutes(i.SecondsSinceFix);
            if (RecordingModes.UsesRunAnalysis(i.Mode) && i.Live != null && i.Live.Kind != LiveKind.Unknown) return LiveLine(i.Live);
            switch (i.Mode)
            {
                case RecordingMode.Logger: return "záznam · " + Elapsed(i.Elapsed);
                case RecordingMode.Ski: return Meters(i.VerticalMeters) + " · " + i.Runs + " " + Plural(i.Runs, "jízda", "jízdy", "jízd");
                case RecordingMode.SkiTouring: return "\u25B2 " + Meters(i.AscentMeters);
                default: return Km(i.DistanceMeters) + " · " + Elapsed(i.Elapsed);
            }
        }

        // The back side is system text and wraps after about 12 characters, so every value has a line of its own.
        private static void FillBack(TileModel m, TileInput i)
        {
            var lines = new StringBuilder();
            switch (i.Mode)
            {
                case RecordingMode.Ski:
                    m.BackTitle = string.IsNullOrEmpty(i.ResortName) ? "lyžování" : i.ResortName;
                    Line(lines, Meters(i.VerticalMeters) + " vertikála");
                    Line(lines, Km(i.DistanceMeters));
                    Line(lines, Elapsed(i.ActiveTime));
                    Line(lines, "max " + (i.MaxSpeedMetersPerSecond * 3.6).ToString("0", Cs) + " km/h");
                    break;
                case RecordingMode.SkiTouring:
                    m.BackTitle = "skialpy";
                    Line(lines, "\u25B2 " + Meters(i.AscentMeters));
                    Line(lines, "\u25BC " + Meters(i.DescentMeters));
                    Line(lines, Km(i.DistanceMeters));
                    Line(lines, Elapsed(i.ActiveTime));
                    break;
                case RecordingMode.Hike:
                    m.BackTitle = "turistika";
                    Line(lines, "\u25B2 " + Meters(i.AscentMeters));
                    Line(lines, "\u25BC " + Meters(i.DescentMeters));
                    if (i.AltitudeNow.HasValue) Line(lines, Meters(i.AltitudeNow.Value) + " n. m.");
                    Line(lines, "pohyb " + Elapsed(i.ActiveTime));
                    break;
                case RecordingMode.Walk:
                    break;   // the walk keeps everything on the front
                default:
                    m.BackTitle = "GPS záznam";
                    if (!string.IsNullOrEmpty(i.LastFixLocalTime)) Line(lines, "bod " + i.LastFixLocalTime);
                    if (i.AccuracyMeters.HasValue) Line(lines, "\u00B1" + i.AccuracyMeters.Value.ToString("0", Cs) + " m");
                    Line(lines, "po " + i.GpsIntervalSeconds + " s");
                    Line(lines, i.Points + " " + Plural(i.Points, "bod", "body", "bodů"));
                    break;
            }

            m.BackContent = lines.ToString();
        }

        private static void Line(StringBuilder sb, string text)
        {
            if (sb.Length > 0) sb.Append('\n');
            sb.Append(text);
        }

        /// <summary>One short line of the numbers that matter in the mode (for pause, bad signal and save).</summary>
        private static string Summary(TileInput i)
        {
            switch (i.Mode)
            {
                case RecordingMode.Ski: return Meters(i.VerticalMeters) + " · " + i.Runs + " " + Plural(i.Runs, "jízda", "jízdy", "jízd");
                case RecordingMode.SkiTouring: return "▲ " + Meters(i.AscentMeters);
                case RecordingMode.Logger: return i.Points + " " + Plural(i.Points, "bod", "body", "bodů");
                default: return Km(i.DistanceMeters);
            }
        }

        // ---- formats ----

        private static string Meters(double m)
        {
            return Math.Round(m).ToString("N0", Cs) + " m";
        }

        private static string Km(double meters)
        {
            return (meters / 1000.0).ToString(meters >= 100000 ? "0" : "0.0", Cs) + " km";
        }

        private static string Elapsed(TimeSpan t)
        {
            if (t.TotalMinutes < 60) return Math.Max(0, (int)t.TotalMinutes) + " min";
            return ((int)t.TotalHours).ToString(Cs) + ":" + t.Minutes.ToString("00", Cs) + " h";
        }

        private static string Minutes(double seconds)
        {
            return Math.Max(1, (int)Math.Round(seconds / 60.0)) + " min";
        }

        private static string Pace(TileInput i)
        {
            if (i.DistanceMeters < 100 || i.ActiveTime.TotalSeconds < 30) return "–";
            var secondsPerKm = i.ActiveTime.TotalSeconds / (i.DistanceMeters / 1000.0);
            if (secondsPerKm > 3600) return "–";
            return ((int)(secondsPerKm / 60)).ToString(Cs) + ":" + ((int)secondsPerKm % 60).ToString("00", Cs) + " min/km";
        }

        private static string Plural(int n, string one, string few, string many)
        {
            if (n == 1) return one;
            if (n >= 2 && n <= 4) return few;
            return many;
        }
    }
}
