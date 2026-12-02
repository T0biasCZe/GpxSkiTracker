using System;

namespace GpxSkiTracker.ViewModels
{
    public class GpsSample
    {
        public double Latitude { get; set; }

        public double Longitude { get; set; }

        public double? Altitude { get; set; }

        public double? AccuracyMeters { get; set; }

        // Ground speed from the GPS (Doppler based, m/s); null when the platform does not report it.
        public double? SpeedMetersPerSecond { get; set; }

        // Direction of travel in degrees from true north (0-360); null when unknown.
        public double? CourseDegrees { get; set; }

        // Accelerometer reading in g (device axes); null when no accelerometer is available.
        public double? AccelerationX { get; set; }

        public double? AccelerationY { get; set; }

        public double? AccelerationZ { get; set; }

        // Spread (standard deviation, g) of the size of the acceleration over all readings since the previous fix: how much the phone shakes
        // (a run on snow ~0.3, a lift ~0.03). Null in older recordings and for repeated fixes.
        public double? AccelVibrationG { get; set; }

        // Phone compass heading in degrees (orientation of the device, not direction of travel).
        public double? CompassMagneticDegrees { get; set; }

        // Same heading corrected to true north; null when the platform cannot provide it.
        public double? CompassTrueDegrees { get; set; }

        // True when position, accuracy, speed and course are identical to the previous sample,
        // i.e. no new GPS fix arrived and the last known one was recorded again.
        public bool IsRepeat { get; set; }

        // When the GPS fix itself was taken, as reported by the platform. UtcTimestamp is when the sample was recorded,
        // which can lag behind a fix delivered late (e.g. a Wi-Fi or cell fix); null for samples recorded before this field existed.
        public DateTime? FixTimestampUtc { get; set; }

        public DateTime UtcTimestamp { get; set; }

        public int TimezoneOffsetMinutes { get; set; }

        public string ColorHex { get; set; }
    }
}