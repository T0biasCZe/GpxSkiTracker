using System;
using System.Globalization;

namespace GpxSkiTracker.Analysis.Models
{
    public class SkiSection
    {
        public SkiSectionType Type { get; set; }

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        public int PointCount { get; set; }

        public int StartPointIndex { get; set; }

        public int EndPointIndex { get; set; }

        public double DistanceMeters { get; set; }

        public double AltitudeChangeMeters { get; set; }

        public double AverageSpeedMetersPerSecond { get; set; }

        // ---- filled by analyzer V2 only (docs\analyzer\ANALYZER-V2-PLAN.md, chapter 3.1) ----

        public SkiSectionKind Kind { get; set; }

        public string LiftId { get; set; }

        public string LiftName { get; set; }

        public LiftMatchKind LiftMatch { get; set; }

        /// <summary>Altitude range of a run / climb (max - min of the smoothed altitude); ascent of a lift.</summary>
        public double VerticalMeters { get; set; }

        /// <summary>Main piste of a run (the one it covers most; spare connectors only when nothing else fits).</summary>
        public string RunName { get; set; }

        public string RunDifficulty { get; set; }

        /// <summary>All pistes the run followed, in the order of the ride.</summary>
        public System.Collections.Generic.List<string> RunNames { get; set; }

        public double MaxSpeedMetersPerSecond { get; set; }

        /// <summary>Vertical of a run for statistics: the altitude range of analyzer V2, the altitude change of the old analyzer.</summary>
        public double EffectiveVerticalMeters
        {
            get { return VerticalMeters > 0 ? VerticalMeters : Math.Abs(AltitudeChangeMeters); }
        }

        public double AverageMovingSpeedMetersPerSecond { get; set; }

        /// <summary>Standing inside a run that is not shown as its own section.</summary>
        public double PausedSeconds { get; set; }

        public double Confidence { get; set; }

        /// <summary>The section reaches the end of a recording that is still running, so it may change.</summary>
        public bool IsProvisional { get; set; }

        public string TypeText
        {
            get { return ToTypeText(Type); }
        }

        public string DurationText
        {
            get
            {
                var duration = EndUtc - StartUtc;
                if (duration < TimeSpan.Zero)
                {
                    duration = TimeSpan.Zero;
                }

                return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", (int)duration.TotalHours, duration.Minutes, duration.Seconds);
            }
        }

        public TimeSpan Duration
        {
            get
            {
                var duration = EndUtc - StartUtc;
                return duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            }
        }

        public string SummaryText
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "{0} | body: {1} | vzdálenost: {2:0.0} m | převýšení: {3:0.0} m",
                    TypeText,
                    PointCount,
                    DistanceMeters,
                    AltitudeChangeMeters);
            }
        }

        public static string ToTypeText(SkiSectionType type)
        {
            switch (type)
            {
                case SkiSectionType.Downhill:
                    return "Sjezd";
                case SkiSectionType.Uphill:
                    return "Výjezd";
                case SkiSectionType.Waiting:
                    return "Čekání";
                case SkiSectionType.Transfer:
                    return "Transfer";
                default:
                    return "Neznámé";
            }
        }
    }
}
