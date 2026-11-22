using System;

namespace GpxSkiTracker.Analysis.Models
{
    public class AnalysisOptions
    {
        public int TrimStartPoints { get; set; }

        public int TrimEndPoints { get; set; }

        public TimeSpan MinSectionDuration { get; set; }

        public double MinSpeedDownhillMetersPerSecond { get; set; }

        public double MinSpeedUphillMetersPerSecond { get; set; }

        public double MinAbsoluteVerticalSpeedMetersPerSecond { get; set; }

        public double MinDistanceForMovementMeters { get; set; }

        public double WaitingSpeedMetersPerSecond { get; set; }

        public double WaitingAccuracyMeters { get; set; }

        public int SmoothingWindowSize { get; set; }

        public int TrendLookbackSeconds { get; set; }

        public int TrendLookaheadSeconds { get; set; }

        public int TrendMinWindowSeconds { get; set; }

        public double TrendSwitchAltitudeThresholdMeters { get; set; }

        public static AnalysisOptions CreateDefault()
        {
            return new AnalysisOptions
            {
                TrimStartPoints = 0,
                TrimEndPoints = 0,
                MinSectionDuration = TimeSpan.FromSeconds(8),
                MinSpeedDownhillMetersPerSecond = 1.5,
                MinSpeedUphillMetersPerSecond = 0.6,
                MinAbsoluteVerticalSpeedMetersPerSecond = 0.2,
                MinDistanceForMovementMeters = 4.0,
                WaitingSpeedMetersPerSecond = 0.35,
                WaitingAccuracyMeters = 80.0,
                SmoothingWindowSize = 5,
                TrendLookbackSeconds = 45,
                TrendLookaheadSeconds = 45,
                TrendMinWindowSeconds = 20,
                TrendSwitchAltitudeThresholdMeters = 20.0
            };
        }
    }
}
