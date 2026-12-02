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

        // GPS (Doppler) ground speed in m/s; null when the source has none (old recordings).
        public double? SpeedMps { get; set; }

        // Direction of travel in degrees from true north; null when unknown.
        public double? CourseDeg { get; set; }

        // True when no new fix arrived and the last known one was recorded again.
        public bool IsRepeat { get; set; }

        // Size of the acceleration (g) read at the time of the fix: one snapshot a second; its spread over half a minute tells how much the
        // phone shakes (a run on snow a lot, a lift little). Null when the recording has none.
        public double? AccelG { get; set; }

        // Spread (standard deviation, g) of the size of the acceleration during the second before the fix, from all readings; null when not recorded.
        public double? VibrationG { get; set; }
    }
}
