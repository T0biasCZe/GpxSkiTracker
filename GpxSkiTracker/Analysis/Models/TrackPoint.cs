using System;

namespace GpxSkiTracker.Analysis.Models
{
    public class TrackPoint
    {
        public double Latitude { get; set; }

        public double Longitude { get; set; }

        public double? Altitude { get; set; }

        public double? AccuracyMeters { get; set; }

        public DateTime UtcTimestamp { get; set; }

        public int TimezoneOffsetMinutes { get; set; }

        public string ColorHex { get; set; }
    }
}
