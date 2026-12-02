using System;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>Steps S2 and S3: movement features in a time window around every point and the three scores (run, lift, climb on foot).</summary>
    public sealed class ActivityScores
    {
        public double[] Rate;     // m/min, NaN when unknown
        public double[] RateLong; // m/min over the longer window of climbs on foot
        public double[] Run;
        public double[] Lift;
        public double[] Climb;

        public ActivityScores(int n)
        {
            Rate = new double[n];
            RateLong = new double[n];
            Run = new double[n];
            Lift = new double[n];
            Climb = new double[n];
            for (var i = 0; i < n; i++) { Rate[i] = double.NaN; RateLong[i] = double.NaN; }
        }
    }

    public static class ActivityScorer
    {
        /// <summary>
        /// Scores the points lo..hi (one interval of movement); the window never leaves the interval. touring = a ski touring day: climbing on
        /// foot is the normal way up, also along a lift line.
        /// </summary>
        public static void Score(PreparedTrack t, AnalyzerParameters p, int lo, int hi, ActivityScores s, bool[] near, bool touring)
        {
            var wl = lo;
            var wr = lo;
            var ll = lo;
            var lr = lo;
            for (var i = lo; i <= hi; i++)
            {
                while (wl < i && t.T[wl] < t.T[i] - p.FeatureWindowHalfSeconds) wl++;
                while (wr + 1 <= hi && t.T[wr + 1] <= t.T[i] + p.FeatureWindowHalfSeconds) wr++;
                while (ll < i && t.T[ll] < t.T[i] - p.ClimbWindowHalfSeconds) ll++;
                while (lr + 1 <= hi && t.T[lr + 1] <= t.T[i] + p.ClimbWindowHalfSeconds) lr++;

                var nearCount = 0;
                if (near != null)
                {
                    for (var j = wl; j <= wr; j++) if (near[j]) nearCount++;
                }

                var tracking = near != null && nearCount >= 0.5 * (wr - wl + 1);   // moving along a lift line of the resort
                var rate = Rate(t, wl, wr);
                s.Rate[i] = rate;
                var rateLong = Rate(t, ll, lr);
                s.RateLong[i] = rateLong;

                double sumSpeed = 0;
                var inBand = 0;
                var count = 0;
                var doppler = 0;
                for (var j = wl; j <= wr; j++)
                {
                    var v = t.Speed[j];
                    sumSpeed += v;
                    count++;
                    if (v >= 1.5 && v <= 8.5) inBand++;
                    if (t.Doppler[j]) doppler++;
                }

                // the pace of a climb is judged over the long window (stops for breath, zigzags)
                double sumLong = 0;
                var slow = 0;
                var countLong = 0;
                for (var j = ll; j <= lr; j++)
                {
                    var v = t.Speed[j];
                    sumLong += v;
                    countLong++;
                    if (v >= 0.3 && v < p.ClimbMaxSpeedMps) slow++;
                }

                var meanSpeed = count > 0 ? sumSpeed / count : 0;
                var meanLong = countLong > 0 ? sumLong / countLong : 0;
                var bandFrac = count > 0 ? (double)inBand / count : 0;
                var slowFrac = countLong > 0 ? (double)slow / countLong : 0;
                var hasDoppler = count > 0 && doppler >= 0.7 * count;
                var cov = SpeedVariation(t, p, wl, wr, meanSpeed);
                var headSd = HeadingSpread(t, wl, wr);
                var vib = p.UseVibration && t.HasAccel ? Vibration(t, wl, wr) : double.NaN;

                s.Run[i] = RunScore(p, rate, meanSpeed, tracking, vib);
                s.Lift[i] = LiftScore(p, rate, headSd, bandFrac, cov, tracking, hasDoppler ? p.SmoothMaxDoppler : p.SmoothMaxPositional, vib);
                s.Climb[i] = ClimbScore(p, rateLong, slowFrac, meanLong, cov, tracking, touring, hasDoppler);
            }
        }

        /// <summary>
        /// How much the phone shakes around the point (g): the mean of the per-second spreads when they were recorded, else the spread of the
        /// one-a-second snapshots of the acceleration (taken at random moments, their spread estimates the same thing). NaN when unknown.
        /// </summary>
        private static double Vibration(PreparedTrack t, int a, int b)
        {
            double sum = 0;
            var n = 0;
            for (var j = a; j <= b; j++)
            {
                if (!double.IsNaN(t.Vibration[j])) { sum += t.Vibration[j]; n++; }
            }

            if (n >= 5 && n >= 0.5 * (b - a + 1)) return sum / n;

            double s1 = 0, s2 = 0;
            n = 0;
            for (var j = a; j <= b; j++)
            {
                var g = t.AccelG[j];
                if (double.IsNaN(g)) continue;
                s1 += g; s2 += g * g; n++;
            }

            if (n < 8 || n < 0.5 * (b - a + 1)) return double.NaN;
            var mean = s1 / n;
            return Math.Sqrt(Math.Max(0, s2 / n - mean * mean));
        }

        /// <summary>Slope of the regression line of altitude over time, in m/min.</summary>
        private static double Rate(PreparedTrack t, int a, int b)
        {
            var n = 0;
            double st = 0, sa = 0, stt = 0, sta = 0;
            var tmin = double.MaxValue;
            var tmax = double.MinValue;
            var t0 = t.T[a];
            for (var j = a; j <= b; j++)
            {
                if (double.IsNaN(t.Alt[j])) continue;
                var x = t.T[j] - t0;
                n++;
                st += x;
                sa += t.Alt[j];
                stt += x * x;
                sta += x * t.Alt[j];
                tmin = Math.Min(tmin, x);
                tmax = Math.Max(tmax, x);
            }

            if (n < 5 || tmax - tmin < 12)
            {
                return double.NaN;
            }

            var den = n * stt - st * st;
            if (Math.Abs(den) < 1e-9)
            {
                return double.NaN;
            }

            return (n * sta - st * sa) / den * 60.0;
        }

        private static double SpeedVariation(PreparedTrack t, AnalyzerParameters p, int a, int b, double mean)
        {
            if (mean < 0.5) return double.NaN;
            double sum = 0, sq = 0;
            var n = 0;
            for (var j = a; j <= b; j++)
            {
                if (j > a && t.T[j] - t.T[j - 1] > p.GapSeconds) continue;
                var d = t.Speed[j] - mean;
                sq += d * d;
                n++;
                sum += t.Speed[j];
            }

            if (n < 4) return double.NaN;
            return Math.Sqrt(sq / n) / mean;
        }

        /// <summary>Circular standard deviation of the direction in degrees (only points that move).</summary>
        private static double HeadingSpread(PreparedTrack t, int a, int b)
        {
            double sx = 0, sy = 0;
            var n = 0;
            for (var j = a; j <= b; j++)
            {
                if (double.IsNaN(t.Course[j]) || t.Speed[j] <= 1.0) continue;
                var r = t.Course[j] * Math.PI / 180.0;
                sx += Math.Cos(r);
                sy += Math.Sin(r);
                n++;
            }

            if (n < 4) return double.NaN;
            var len = Math.Sqrt(sx * sx + sy * sy) / n;
            if (len <= 1e-6) return 180;
            return Math.Sqrt(-2.0 * Math.Log(Math.Min(1.0, len))) * 180.0 / Math.PI;
        }

        private static double RunScore(AnalyzerParameters p, double rate, double v, bool tracking, double vib)
        {
            double s = 0;
            if (!double.IsNaN(rate) && rate < -p.RateMinMetersPerMinute)
            {
                s += 0.45 * Math.Min(-rate / p.RateFullRunMetersPerMinute, 1.0);
            }

            if (v >= 1.5) s += 0.35;
            else if (v >= 0.8) s += 0.35 * (v - 0.8) / 0.7;

            if (!tracking) s += 0.20;   // no lift candidate
            if (!double.IsNaN(vib))
            {
                if (vib >= p.VibrationRunMin) s += 0.10;          // the snow shakes the phone
                else if (vib < p.VibrationNoRun) s -= 0.15;      // riding smoothly downhill is not skiing
            }

            return Math.Max(0, Math.Min(1.0, s));
        }

        /// <summary>smoothMax: the speed variation under which the ride counts as smooth (much lower for the Doppler speed than for positions).</summary>
        private static double LiftScore(AnalyzerParameters p, double rate, double headSd, double bandFrac, double cov, bool tracking, double smoothMax, double vib)
        {
            double s = tracking ? 0.30 : 0;
            if (!double.IsNaN(headSd) && headSd < 35) s += 0.25 * (1 - headSd / 35.0);
            if (!double.IsNaN(rate) && rate > p.RateMinMetersPerMinute) s += 0.25;
            if (bandFrac >= 0.55) s += 0.20 * bandFrac;
            if (!double.IsNaN(cov) && cov < smoothMax) s += 0.15 * (1 - cov / smoothMax);

            if (!double.IsNaN(vib))
            {
                // a chair or a cabin hardly shakes the phone; skiing or walking does
                var calm = vib <= p.VibrationLiftMax ? 1.0 : vib >= p.VibrationRunMin ? 0.0 : (p.VibrationRunMin - vib) / (p.VibrationRunMin - p.VibrationLiftMax);
                s += 0.15 * calm;
                if (vib > p.VibrationNoLift) s = Math.Min(s, 0.5);
            }

            // without a climb it is not a lift, however smooth and straight the movement is
            if (double.IsNaN(rate) || rate < 5) s = Math.Min(s, 0.5);
            return Math.Min(1.0, s);
        }

        /// <summary>
        /// Climbing on foot or skinning: 5-20 m/min, slower than 1.6 m/s; rate is the long-window rate. On a resort day a smooth climb along
        /// a lift line is the lift (a magic carpet too); on a touring day skinning next to a lift is still a climb.
        /// </summary>
        private static double ClimbScore(AnalyzerParameters p, double rate, double slowFrac, double meanSpeed, double cov, bool tracking, bool touring, bool hasDoppler)
        {
            if (tracking && !touring) return 0;
            if (double.IsNaN(rate) || rate < p.ClimbRateMinMetersPerMinute) return 0;
            if (meanSpeed > p.ClimbMaxSpeedMps) return 0;
            if (!touring && hasDoppler && !double.IsNaN(cov) && cov < 0.05) return 0;   // a conveyor; the speed from positions is too noisy to tell
            double s = 0.45 * Math.Min(rate / p.RateFullClimbMetersPerMinute, 1.0);
            if (slowFrac >= 0.5) s += 0.35 * slowFrac;
            s += 0.20;
            return Math.Min(1.0, s);
        }
    }
}
