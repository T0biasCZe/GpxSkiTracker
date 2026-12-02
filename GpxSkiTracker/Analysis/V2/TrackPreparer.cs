using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.Services;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>Step S0 of the plan: quality gate, stale fixes, jump test, altitude plausibility and smoothing, speed, course, gaps.</summary>
    public static class TrackPreparer
    {
        public static PreparedTrack Prepare(IList<TrackPoint> input, AnalyzerParameters p)
        {
            var kept = SelectPoints(input, p);
            var n = kept.Count;
            var track = new PreparedTrack
            {
                Count = n,
                Orig = kept.ToArray(),
                Utc = new DateTime[n],
                T = new double[n],
                X = new double[n],
                Y = new double[n],
                Alt = new double[n],
                Speed = new double[n],
                Course = new double[n],
                Good = new bool[n],
                Doppler = new bool[n],
                AccelG = new double[n],
                Vibration = new double[n],
                StepDist = new double[n],
                GapBefore = new GapKind[n]
            };
            if (n == 0)
            {
                return track;
            }

            var first = input[kept[0]];
            var cosLat = Math.Cos(first.Latitude * Math.PI / 180.0);
            track.OriginLat = first.Latitude;
            track.OriginLon = first.Longitude;
            track.CosLat = cosLat;
            var rawAlt = new double[n];
            for (var i = 0; i < n; i++)
            {
                var pt = input[kept[i]];
                track.Utc[i] = pt.UtcTimestamp;
                track.T[i] = (pt.UtcTimestamp - first.UtcTimestamp).TotalSeconds;
                track.X[i] = (pt.Longitude - first.Longitude) * cosLat * 111320.0;
                track.Y[i] = (pt.Latitude - first.Latitude) * 110574.0;
                track.Good[i] = !pt.AccuracyMeters.HasValue || pt.AccuracyMeters.Value <= p.WeakAccuracyMeters;
                rawAlt[i] = pt.Altitude.HasValue ? pt.Altitude.Value : double.NaN;
                track.AccelG[i] = pt.AccelG.HasValue ? pt.AccelG.Value : double.NaN;
                track.Vibration[i] = pt.VibrationG.HasValue ? pt.VibrationG.Value : double.NaN;
                if (pt.AccelG.HasValue || pt.VibrationG.HasValue) track.HasAccel = true;
                if (i > 0)
                {
                    track.StepDist[i] = track.Dist(i - 1, i);
                }
            }

            FilterAltitude(track, rawAlt);
            SmoothAltitude(track, rawAlt);
            ComputeSpeedAndCourse(track, input);
            ClassifyGaps(track, p);
            return track;
        }

        private static List<int> SelectPoints(IList<TrackPoint> input, AnalyzerParameters p)
        {
            var order = new List<int>();
            for (var i = 0; i < input.Count; i++)
            {
                if (input[i] != null)
                {
                    order.Add(i);
                }
            }

            order = order.OrderBy(i => input[i].UtcTimestamp).ToList();   // OrderBy is stable

            var kept = new List<int>();
            var pending = new List<int>();
            TrackPoint prev = null;
            foreach (var idx in order)
            {
                var pt = input[idx];
                if (pt.IsRepeat)
                {
                    continue;
                }

                if (prev != null && pt.UtcTimestamp <= prev.UtcTimestamp)
                {
                    continue;
                }

                if (pt.AccuracyMeters.HasValue && pt.AccuracyMeters.Value > p.MaxAccuracyMeters)
                {
                    continue;
                }

                if (prev != null)
                {
                    var dt = (pt.UtcTimestamp - prev.UtcTimestamp).TotalSeconds;

                    // the platform repeats the last known position after a gap: not a new observation
                    if (dt > 5 && pt.Latitude == prev.Latitude && pt.Longitude == prev.Longitude)
                    {
                        continue;
                    }

                    var d = GeoDetectionHelpers.DistanceMeters(prev.Latitude, prev.Longitude, pt.Latitude, pt.Longitude);
                    if (dt < 60 && d / dt > p.MaxJumpSpeedMps)
                    {
                        // a jump: believed again only after several points that agree with each other
                        if (pending.Count > 0)
                        {
                            var last = input[pending[pending.Count - 1]];
                            var ld = GeoDetectionHelpers.DistanceMeters(last.Latitude, last.Longitude, pt.Latitude, pt.Longitude);
                            var ldt = Math.Max(0.5, (pt.UtcTimestamp - last.UtcTimestamp).TotalSeconds);
                            if (ld / ldt > p.MaxJumpSpeedMps)
                            {
                                pending.Clear();
                            }
                        }

                        pending.Add(idx);
                        if (pending.Count >= p.RecoveryGoodPoints)
                        {
                            kept.AddRange(pending);
                            prev = input[pending[pending.Count - 1]];
                            pending.Clear();
                        }

                        continue;
                    }
                }

                pending.Clear();
                kept.Add(idx);
                prev = pt;
            }

            return kept;
        }

        /// <summary>Altitude plausibility (Q2): a value that jumps faster than a skier can climb is replaced by NaN.</summary>
        private static void FilterAltitude(PreparedTrack t, double[] alt)
        {
            DropFrozenAltitude(t, alt);
            DropImpossibleAltitude(t, alt);

            var last = -1;
            var rejects = 0;
            for (var i = 0; i < t.Count; i++)
            {
                if (double.IsNaN(alt[i]))
                {
                    continue;
                }

                if (last >= 0)
                {
                    var dt = t.T[i] - t.T[last];
                    var vr = Math.Abs(alt[i] - alt[last]) / Math.Max(dt, 0.5);
                    var vh = t.Dist(last, i) / Math.Max(dt, 0.5);
                    var bad = dt <= 60 && (vr > 22 || (vh > 1 && vr / vh > 3) || (vh <= 1 && vr > 2));
                    if (bad && rejects < 5)
                    {
                        rejects++;
                        alt[i] = double.NaN;
                        continue;
                    }
                }

                rejects = 0;
                last = i;
            }
        }

        /// <summary>
        /// A cold GPS can report nonsense heights for minutes (the Lumia on 30. 11. 2026: 9 500 m for 3 min with 44-100 m accuracy, while
        /// the day was at 1 100-2 000 m). The jump test cannot catch it when such a value is the first one: it then rejects the true heights.
        /// No ski day spans more than ~2 800 m, so heights farther than MaxAltitudeFromMedian from the median of the day are dropped first.
        /// </summary>
        private static void DropImpossibleAltitude(PreparedTrack t, double[] alt)
        {
            var values = new List<double>();
            for (var i = 0; i < t.Count; i++)
            {
                if (!double.IsNaN(alt[i]) && t.Good[i]) values.Add(alt[i]);
            }

            if (values.Count < 10)
            {
                values.Clear();
                for (var i = 0; i < t.Count; i++) if (!double.IsNaN(alt[i])) values.Add(alt[i]);
            }

            if (values.Count == 0) return;
            values.Sort();
            var median = values[values.Count / 2];
            for (var i = 0; i < t.Count; i++)
            {
                if (!double.IsNaN(alt[i]) && (Math.Abs(alt[i] - median) > MaxAltitudeFromMedian || alt[i] < -500 || alt[i] > 9000))
                {
                    alt[i] = double.NaN;
                }
            }
        }

        private const double MaxAltitudeFromMedian = 3000;

        /// <summary>
        /// Some sources (exports of other apps) keep the last altitude while the skier moves on: the same value for 8 s or more at 3 m/s or faster
        /// is not a measurement. Only the first value of such a stretch is kept.
        /// </summary>
        private static void DropFrozenAltitude(PreparedTrack t, double[] alt)
        {
            var i = 0;
            while (i < t.Count)
            {
                if (double.IsNaN(alt[i])) { i++; continue; }
                var j = i;
                while (j + 1 < t.Count && alt[j + 1] == alt[i]) j++;
                var dt = t.T[j] - t.T[i];
                if (j > i && dt >= 8 && t.Dist(i, j) / dt >= 3.0)
                {
                    for (var k = i + 1; k <= j; k++) alt[k] = double.NaN;
                }

                i = j + 1;
            }
        }

        /// <summary>Median of +-3 s, then mean of those medians over +-2 s: no lag, spikes do not survive.</summary>
        private static void SmoothAltitude(PreparedTrack t, double[] alt)
        {
            var n = t.Count;
            var med = new double[n];
            var buffer = new List<double>();
            var lo = 0;
            var hi = 0;
            for (var i = 0; i < n; i++)
            {
                while (lo < i && t.T[lo] < t.T[i] - 3) lo++;
                while (hi + 1 < n && t.T[hi + 1] <= t.T[i] + 3) hi++;
                buffer.Clear();
                for (var j = lo; j <= hi; j++)
                {
                    if (!double.IsNaN(alt[j])) buffer.Add(alt[j]);
                }

                if (buffer.Count == 0)
                {
                    med[i] = double.NaN;
                    continue;
                }

                buffer.Sort();
                med[i] = buffer.Count % 2 == 1 ? buffer[buffer.Count / 2] : (buffer[buffer.Count / 2 - 1] + buffer[buffer.Count / 2]) / 2;
            }

            lo = 0;
            hi = 0;
            for (var i = 0; i < n; i++)
            {
                while (lo < i && t.T[lo] < t.T[i] - 2) lo++;
                while (hi + 1 < n && t.T[hi + 1] <= t.T[i] + 2) hi++;
                double sum = 0;
                var c = 0;
                for (var j = lo; j <= hi; j++)
                {
                    if (!double.IsNaN(med[j])) { sum += med[j]; c++; }
                }

                t.Alt[i] = c > 0 ? sum / c : double.NaN;
            }

            // short holes are filled by interpolation
            for (var i = 0; i < n; i++)
            {
                if (!double.IsNaN(t.Alt[i])) continue;
                var a = i - 1;
                while (a >= 0 && double.IsNaN(t.Alt[a])) a--;
                var b = i + 1;
                while (b < n && double.IsNaN(t.Alt[b])) b++;
                if (a >= 0 && b < n && t.T[i] - t.T[a] <= 120 && t.T[b] - t.T[i] <= 120)
                {
                    var f = (t.T[i] - t.T[a]) / (t.T[b] - t.T[a]);
                    t.Alt[i] = t.Alt[a] + f * (t.Alt[b] - t.Alt[a]);
                }
            }
        }

        private static void ComputeSpeedAndCourse(PreparedTrack t, IList<TrackPoint> input)
        {
            var n = t.Count;
            var a = 0;
            var b = 0;
            for (var i = 0; i < n; i++)
            {
                while (a < i && t.T[a] < t.T[i] - 2) a++;
                while (b + 1 < n && t.T[b + 1] <= t.T[i] + 2) b++;

                double speed;
                if (a == b)
                {
                    var dt = i > 0 ? t.T[i] - t.T[i - 1] : 0;
                    speed = dt > 0 ? t.StepDist[i] / dt : 0;
                }
                else
                {
                    speed = t.Dist(a, b) / Math.Max(0.5, t.T[b] - t.T[a]);
                }

                var pt = input[t.Orig[i]];
                if (pt.SpeedMps.HasValue && pt.SpeedMps.Value >= 0 && pt.SpeedMps.Value < 60)
                {
                    speed = pt.SpeedMps.Value;
                    t.HasDopplerSpeed = true;
                    t.Doppler[i] = true;
                }

                t.Speed[i] = speed;

                var course = double.NaN;
                if (speed > 1.0)
                {
                    if (pt.CourseDeg.HasValue && pt.CourseDeg.Value >= 0 && pt.CourseDeg.Value <= 360)
                    {
                        course = pt.CourseDeg.Value;
                    }
                    else if (a != b)
                    {
                        var dx = t.X[b] - t.X[a];
                        var dy = t.Y[b] - t.Y[a];
                        if (dx * dx + dy * dy > 1)
                        {
                            course = (Math.Atan2(dx, dy) * 180.0 / Math.PI + 360.0) % 360.0;
                        }
                    }
                }

                t.Course[i] = course;
            }
        }

        private static void ClassifyGaps(PreparedTrack t, AnalyzerParameters p)
        {
            for (var i = 1; i < t.Count; i++)
            {
                var dt = t.T[i] - t.T[i - 1];
                if (dt <= p.GapSeconds)
                {
                    continue;
                }

                var d = t.StepDist[i];
                if (dt > p.NoDataGapSeconds && d > p.NoDataGapMeters)
                {
                    t.GapBefore[i] = GapKind.Hard;
                }
                else if (d <= p.StationaryGapMeters)
                {
                    t.GapBefore[i] = GapKind.Stationary;
                }
                else if (dt > p.MaxBridgedGapSeconds)
                {
                    t.GapBefore[i] = GapKind.Hard;
                }
                else
                {
                    t.GapBefore[i] = GapKind.Bridged;
                }
            }
        }
    }
}
