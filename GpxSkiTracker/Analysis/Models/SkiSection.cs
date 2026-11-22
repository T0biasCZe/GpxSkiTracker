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
