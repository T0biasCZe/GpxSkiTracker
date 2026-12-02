using System;
using System.Collections.Generic;

namespace GpxSkiTracker.ViewModels
{
    /// <summary>
    /// Numbers for the live recording screen (distance, active time, altitude, ascent / descent, speed), computed incrementally from the
    /// samples of the current session. Pure logic without UI so it can be tested on a PC.
    /// </summary>
    public sealed class LiveSessionStats
    {
        /// <summary>Altitude has to change by this much before ascent / descent is counted (GPS altitude jitters).</summary>
        public const double AltitudeStepMeters = 3.0;

        /// <summary>A gap between two samples longer than this is a pause, not active time.</summary>
        public static readonly TimeSpan MaxActiveGap = TimeSpan.FromSeconds(30);

        /// <summary>Fixes worse than this are ignored for distance (they would add GPS noise).</summary>
        public const double MaxAccuracyMeters = 50.0;

        /// <summary>
        /// Only fixes this good count for the top speed and the heights. With a weak signal the receiver keeps extrapolating: on 30. 11. 2026
        /// its Doppler speed rose to 27.5 m/s (99 km/h) at 60-77 m accuracy while the true runs peaked at 21-23 m/s.
        /// </summary>
        public const double MaxAccuracyForSpeedMeters = 20.0;

        /// <summary>A step faster than this is a jump of the position, not movement (not added to the distance).</summary>
        public const double MaxStepSpeedMps = 40.0;

        /// <summary>Heights that change faster than this between two good fixes are not believed (a cold GPS reported 9 500 m for minutes).</summary>
        public const double MaxClimbRateMps = 15.0;

        private IList<GpsSample> _samples;
        private int _startIndex = -1;
        private int _processed;
        private GpsSample _previous;
        private double _altitudeReference = double.NaN;
        private TimeSpan _shortestGap = TimeSpan.MaxValue;   // about the sampling interval of the recording
        private readonly List<double> _lastSpeeds = new List<double>();
        private DateTime _lastSpeedUtc = DateTime.MinValue;
        private double _pendingAltitude = double.NaN;
        private DateTime _pendingAltitudeUtc;
        private DateTime _referenceUtc;          // time of _lastCommitted
        private double _lastCommitted = double.NaN;

        public double DistanceMeters { get; private set; }
        public TimeSpan ActiveTime { get; private set; }
        public double AscentMeters { get; private set; }
        public double DescentMeters { get; private set; }
        public double? MinAltitude { get; private set; }
        public double? MaxAltitude { get; private set; }
        public double? CurrentAltitude { get; private set; }
        public double MaxSpeedMetersPerSecond { get; private set; }

        /// <summary>Speed of the last fix in m/s; 0 when the last sample is older than <paramref name="staleAfter"/>.</summary>
        public double CurrentSpeedMetersPerSecond { get; private set; }

        public int SampleCount { get; private set; }

        public double AverageMovingSpeedMetersPerSecond
        {
            get { return ActiveTime.TotalSeconds > 1 ? DistanceMeters / ActiveTime.TotalSeconds : 0; }
        }

        /// <summary>Processes the samples added since the last call. A different list, a new start index or a shorter list restarts the computation.</summary>
        public void Update(IList<GpsSample> samples, int startIndex, DateTime nowUtc)
        {
            if (samples == null) { Reset(); return; }
            if (!ReferenceEquals(samples, _samples) || startIndex != _startIndex || samples.Count < _processed)
            {
                Reset();
                _samples = samples;
                _startIndex = startIndex;
                _processed = Math.Max(0, startIndex);
            }

            for (var i = _processed; i < samples.Count; i++) Add(samples[i]);
            _processed = samples.Count;
            SampleCount = Math.Max(0, samples.Count - Math.Max(0, startIndex));

            var last = samples.Count > _startIndex && samples.Count > 0 ? samples[samples.Count - 1] : null;
            CurrentSpeedMetersPerSecond = last != null && last.SpeedMetersPerSecond.HasValue && (nowUtc - last.UtcTimestamp) < TimeSpan.FromSeconds(5)
                ? Math.Max(0, last.SpeedMetersPerSecond.Value) : 0;
            CurrentAltitude = last != null ? last.Altitude : null;
        }

        public void Reset()
        {
            _samples = null;
            _startIndex = -1;
            _processed = 0;
            _previous = null;
            _altitudeReference = double.NaN;
            _shortestGap = TimeSpan.MaxValue;
            _lastSpeeds.Clear();
            _lastSpeedUtc = DateTime.MinValue;
            _pendingAltitude = double.NaN;
            _lastCommitted = double.NaN;
            DistanceMeters = 0;
            ActiveTime = TimeSpan.Zero;
            AscentMeters = 0;
            DescentMeters = 0;
            MinAltitude = null;
            MaxAltitude = null;
            CurrentAltitude = null;
            MaxSpeedMetersPerSecond = 0;
            CurrentSpeedMetersPerSecond = 0;
            SampleCount = 0;
        }

        private void Add(GpsSample s)
        {
            var good = !s.IsRepeat && s.AccuracyMeters.HasValue && s.AccuracyMeters.Value <= MaxAccuracyForSpeedMeters;
            var time = s.FixTimestampUtc.HasValue && s.FixTimestampUtc.Value <= s.UtcTimestamp.AddSeconds(2) ? s.FixTimestampUtc.Value : s.UtcTimestamp;
            if (good && s.Altitude.HasValue) AddAltitude(s.Altitude.Value, time);
            if (good && s.SpeedMetersPerSecond.HasValue && s.SpeedMetersPerSecond.Value < 60) AddSpeed(s.SpeedMetersPerSecond.Value, time);

            var usable = !s.IsRepeat && (!s.AccuracyMeters.HasValue || s.AccuracyMeters.Value <= MaxAccuracyMeters);
            if (usable)
            {
                if (_previous != null)
                {
                    var gap = s.UtcTimestamp - _previous.UtcTimestamp;
                    if (gap >= TimeSpan.FromMilliseconds(900) && gap < _shortestGap) _shortestGap = gap;
                    // a longer interval (2 - 60 s, Nastavení) must not look like a pause: the limit is 3 x the usual gap, at least 30 s
                    var limit = _shortestGap == TimeSpan.MaxValue ? MaxActiveGap : TimeSpan.FromTicks(Math.Max(MaxActiveGap.Ticks, _shortestGap.Ticks * 3));
                    if (gap > TimeSpan.Zero && gap <= limit)
                    {
                        ActiveTime += gap;
                        var step = HaversineMeters(_previous.Latitude, _previous.Longitude, s.Latitude, s.Longitude);
                        if (step / Math.Max(1, gap.TotalSeconds) <= MaxStepSpeedMps) DistanceMeters += step;
                    }
                }
                _previous = s;
            }
        }

        /// <summary>The top speed is the middle of three Doppler speeds in a row: one value alone (a spike) does not make a record.</summary>
        private void AddSpeed(double speed, DateTime utc)
        {
            if ((utc - _lastSpeedUtc).TotalSeconds > 5) _lastSpeeds.Clear();
            _lastSpeedUtc = utc;
            _lastSpeeds.Add(speed);
            if (_lastSpeeds.Count > 3) _lastSpeeds.RemoveAt(0);
            if (_lastSpeeds.Count < 3) return;
            var a = _lastSpeeds[0];
            var b = _lastSpeeds[1];
            var c = _lastSpeeds[2];
            var median = Math.Max(Math.Min(a, b), Math.Min(Math.Max(a, b), c));
            if (median > MaxSpeedMetersPerSecond) MaxSpeedMetersPerSecond = median;
        }

        /// <summary>
        /// A height counts once the next good fix agrees with it (not faster than MaxClimbRateMps apart); a lone wrong height never counts.
        /// After a jump the next agreeing pair starts again from the new level without adding the jump to the ascent or descent.
        /// </summary>
        private void AddAltitude(double altitude, DateTime utc)
        {
            if (!double.IsNaN(_pendingAltitude))
            {
                var dt = Math.Max(1, (utc - _pendingAltitudeUtc).TotalSeconds);
                if (Math.Abs(altitude - _pendingAltitude) / dt <= MaxClimbRateMps)
                {
                    CommitAltitude(_pendingAltitude, _pendingAltitudeUtc);
                }
            }

            _pendingAltitude = altitude;
            _pendingAltitudeUtc = utc;
        }

        private void CommitAltitude(double altitude, DateTime utc)
        {
            if (!double.IsNaN(_lastCommitted) && Math.Abs(altitude - _lastCommitted) / Math.Max(1, (utc - _referenceUtc).TotalSeconds) > MaxClimbRateMps)
            {
                _altitudeReference = double.NaN;   // the level jumped (a wrong level before): start again here, the jump is not ascent
            }

            _lastCommitted = altitude;
            _referenceUtc = utc;
            if (!MinAltitude.HasValue || altitude < MinAltitude.Value) MinAltitude = altitude;
            if (!MaxAltitude.HasValue || altitude > MaxAltitude.Value) MaxAltitude = altitude;

            if (double.IsNaN(_altitudeReference)) { _altitudeReference = altitude; return; }
            var delta = altitude - _altitudeReference;
            if (delta >= AltitudeStepMeters) { AscentMeters += delta; _altitudeReference = altitude; }
            else if (delta <= -AltitudeStepMeters) { DescentMeters += -delta; _altitudeReference = altitude; }
        }

        public static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371000.0;
            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return R * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        }
    }
}
