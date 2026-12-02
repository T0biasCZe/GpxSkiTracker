using System;
using System.Collections.Generic;
using System.Windows.Media;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.V2;

namespace GpxSkiTracker.ViewModels
{
    /// <summary>
    /// The track as it is drawn on a map (Záznam and Detail). On 30. 11. 2026 the live line crossed half the resort several times: fixes of a
    /// cold or weak GPS far off, fixes handed over in a batch drawn in the order they arrived (forward and back again), and holes in the
    /// recording joined by a straight line. Here the fixes go in the order of the fix time, bad ones are left out, and the line is cut where
    /// nothing is known of the way.
    /// </summary>
    public static class TrackPath
    {
        /// <summary>Fixes less accurate than this are not drawn on the Záznam page.</summary>
        public const double LiveMaxAccuracyMeters = 35;

        /// <summary>Faster than this between two fixes is a jump of the position, not movement.</summary>
        public const double MaxJumpSpeedMps = 35;

        /// <summary>A hole longer than this with a move of more than MaxGapMeters is not joined.</summary>
        public const double MaxGapSeconds = 60;
        public const double MaxGapMeters = 100;

        /// <summary>The fixes worth drawing from start on: not repeated, accurate enough, on the time of the fix, in time order, each once.</summary>
        public static List<GpsSample> Clean(IList<GpsSample> samples, int start, double maxAccuracy)
        {
            var list = new List<GpsSample>();
            for (var i = Math.Max(0, start); i < samples.Count; i++)
            {
                var s = samples[i];
                if (s == null || s.IsRepeat) continue;
                if (s.AccuracyMeters.HasValue && s.AccuracyMeters.Value > maxAccuracy) continue;
                list.Add(WithTime(s, MainViewModel.TimeOf(s)));
            }

            list.Sort((a, b) => a.UtcTimestamp.CompareTo(b.UtcTimestamp));
            var result = new List<GpsSample>(list.Count);
            foreach (var s in list)
            {
                if (result.Count == 0 || s.UtcTimestamp > result[result.Count - 1].UtcTimestamp) result.Add(s);
            }

            return result;
        }

        /// <summary>A copy of the sample with another time (the original stays as it was recorded).</summary>
        public static GpsSample WithTime(GpsSample s, DateTime utc)
        {
            if (utc == s.UtcTimestamp) return s;
            return new GpsSample
            {
                Latitude = s.Latitude, Longitude = s.Longitude, Altitude = s.Altitude, AccuracyMeters = s.AccuracyMeters,
                SpeedMetersPerSecond = s.SpeedMetersPerSecond, CourseDegrees = s.CourseDegrees,
                AccelerationX = s.AccelerationX, AccelerationY = s.AccelerationY, AccelerationZ = s.AccelerationZ, AccelVibrationG = s.AccelVibrationG,
                CompassMagneticDegrees = s.CompassMagneticDegrees, CompassTrueDegrees = s.CompassTrueDegrees,
                IsRepeat = s.IsRepeat, FixTimestampUtc = s.FixTimestampUtc, UtcTimestamp = utc,
                TimezoneOffsetMinutes = s.TimezoneOffsetMinutes, ColorHex = s.ColorHex
            };
        }

        /// <summary>
        /// The times where the line must not go on (the time of the fix after the break): a jump faster than MaxJumpSpeedMps, or a hole longer
        /// than MaxGapSeconds with a move. A single far-off fix gets a break before and after it, so it is not drawn at all.
        /// </summary>
        public static List<DateTime> Breaks(IList<GpsSample> pts)
        {
            var breaks = new List<DateTime>();
            for (var i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1];
                var b = pts[i];
                var dt = (b.UtcTimestamp - a.UtcTimestamp).TotalSeconds;
                var d = LiveSessionStats.HaversineMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                if ((dt > 0 && d / Math.Max(1, dt) > MaxJumpSpeedMps) || (dt > MaxGapSeconds && d > MaxGapMeters))
                {
                    breaks.Add(b.UtcTimestamp);
                }
            }

            return breaks;
        }

        /// <summary>Cuts points in time order (all of them, a simplified or thinned selection) into pieces that do not cross a break.</summary>
        public static List<List<GpsSample>> Pieces(IList<GpsSample> pts, IList<DateTime> breaks)
        {
            var pieces = new List<List<GpsSample>>();
            var current = new List<GpsSample>();
            var k = 0;
            for (var i = 0; i < pts.Count; i++)
            {
                var t = pts[i].UtcTimestamp;
                var cut = false;
                while (k < breaks.Count && breaks[k] <= t)
                {
                    if (i > 0 && breaks[k] > pts[i - 1].UtcTimestamp) cut = true;
                    k++;
                }

                if (cut && current.Count > 0)
                {
                    pieces.Add(current);
                    current = new List<GpsSample>();
                }

                current.Add(pts[i]);
            }

            if (current.Count > 0) pieces.Add(current);
            return pieces;
        }

        // ---- colours of the sections (Detail and the live line on Záznam) ----

        public static readonly Color RunColor = Color.FromArgb(255, 237, 69, 69);
        public static readonly Color LiftColor = Color.FromArgb(255, 77, 148, 245);
        public static readonly Color QueueColor = Color.FromArgb(255, 240, 168, 30);
        public static readonly Color TopColor = Color.FromArgb(255, 150, 190, 215);
        public static readonly Color WaitColor = Color.FromArgb(255, 166, 171, 178);
        public static readonly Color NoDataColor = Color.FromArgb(255, 80, 80, 90);
        public static readonly Color MoveColor = Color.FromArgb(255, 112, 112, 122);

        public static Color SectionColor(SkiSection s)
        {
            switch (s.Kind)
            {
                case SkiSectionKind.LiftQueue: return QueueColor;
                case SkiSectionKind.TopStop: case SkiSectionKind.Transition: return TopColor;
                case SkiSectionKind.Rest: return WaitColor;
                case SkiSectionKind.NoData: return NoDataColor;
                case SkiSectionKind.Glide: case SkiSectionKind.Walk: return MoveColor;
            }

            switch (s.Type)
            {
                case SkiSectionType.Downhill: return RunColor;
                case SkiSectionType.Uphill: return LiftColor;
                case SkiSectionType.Waiting: return WaitColor;
                default: return MoveColor;
            }
        }

        /// <summary>The colour of what is happening now, for the end of the live line the analysis has not reached yet.</summary>
        public static Color LiveColor(LiveKind kind)
        {
            switch (kind)
            {
                case LiveKind.Lift: case LiveKind.Climb: return LiftColor;
                case LiveKind.Queue: return QueueColor;
                case LiveKind.TopStop: return TopColor;
                case LiveKind.Rest: return WaitColor;
                case LiveKind.Transfer: return MoveColor;
                default: return RunColor;
            }
        }

        public static float SectionWidth(SkiSection s)
        {
            return s.Type == SkiSectionType.Downhill ? 5f : s.Type == SkiSectionType.Uphill ? 4f : 3f;
        }
    }
}
