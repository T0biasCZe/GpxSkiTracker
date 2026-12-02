using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    public enum LiveKind
    {
        Unknown,
        Run,
        Lift,
        Queue,
        TopStop,
        Climb,
        Rest,
        Transfer
    }

    /// <summary>What is happening right now (docs\ui\LIVE-TILE-PLAN.md, chapter 5.1).</summary>
    public sealed class LiveState
    {
        public LiveKind Kind;
        /// <summary>Lift in use / queued for / left at the top (when the resort is known).</summary>
        public string LiftName;
        /// <summary>0..1 along the lift line, -1 when unknown.</summary>
        public double Progress = -1;
        public string RunName;
        public string RunDifficulty;
        public double SpeedKmh;
        /// <summary>Climb rate, m per hour (positive up).</summary>
        public double ClimbRatePerHour;
        /// <summary>Time the state has been valid.</summary>
        public double SinceSeconds;
    }

    /// <summary>
    /// Causal state of the skier from the last minute of the track: run, lift (with name and progress), queue, top stop, climb, rest, transfer.
    /// Called every ~10 s with the tail of the recording. The batch analyzer cannot do this (it confirms sections afterwards), so this is a small
    /// separate detector: it looks 30 s back, needs the same answer twice (20 s) before it switches, and uses the lifts and runs of the resort
    /// when they are known. Pure logic, no UI: tested on a PC in tools\analyze (command "live").
    /// </summary>
    public sealed class LiveStateDetector
    {
        private const double WindowSeconds = 30;
        private const double StationaryNetMeters = 10;
        private const double StationaryDopplerMps = 0.8;
        private const double QueueMaxSpeed = 1.6;
        private const double QueueMaxClimb = 15;
        private const double LiftCorridorMeters = 40;
        private const double LiftAngleDegrees = 50;
        private const double StationRadiusMeters = 80;
        private const double RunCorridorMeters = 25;
        private const double AscendMetersPerMinute = 8;
        private const double DescendMetersPerMinute = -20;
        private const double LiftMinSpeed = 2.0;
        private const double RunMinSpeed = 2.0;
        private const double TopStopRecentSeconds = 240;

        private static readonly string[] GenericRunNames = { "connector", "unnamed", "" };

        private LiveState _stable = new LiveState();
        private LiveKind _candidate = LiveKind.Unknown;
        private string _candidateKey;
        private int _candidateCount;
        private DateTime _stableSince = DateTime.MinValue;
        private DateTime _lastT = DateTime.MinValue;
        private DateTime _lastLiftUtc = DateTime.MinValue;

        public ResortContext Resort;

        /// <summary>Numbers of the last evaluation (for the PC test).</summary>
        public string LastDebug;

        public LiveState Current { get { return _stable; } }

        public void Reset()
        {
            _stable = new LiveState();
            _candidate = LiveKind.Unknown;
            _candidateKey = null;
            _candidateCount = 0;
            _stableSince = DateTime.MinValue;
            _lastT = DateTime.MinValue;
            _lastLiftUtc = DateTime.MinValue;
        }

        /// <summary>Evaluates the tail of the recording (oldest first). Calling it again with the same last fix changes nothing.</summary>
        public LiveState Update(IList<TrackPoint> tail, DateTime nowUtc)
        {
            if (tail == null || tail.Count == 0) return _stable;

            var pts = new List<TrackPoint>();
            for (var i = tail.Count - 1; i >= 0; i--)
            {
                var p = tail[i];
                if (p.IsRepeat || (p.AccuracyMeters.HasValue && p.AccuracyMeters.Value > 60)) continue;
                if (pts.Count > 0 && (pts[0].UtcTimestamp - p.UtcTimestamp).TotalSeconds > WindowSeconds) break;   // pts[0] is the newest fix here
                pts.Add(p);
            }

            pts.Reverse();
            if (pts.Count < 4) return _stable;
            var last = pts[pts.Count - 1];
            if (last.UtcTimestamp == _lastT) return _stable;
            if ((nowUtc - last.UtcTimestamp).TotalSeconds > 45) return _stable;   // no fresh fix: keep what we know
            if ((last.UtcTimestamp - pts[0].UtcTimestamp).TotalSeconds < 15) return _stable;
            _lastT = last.UtcTimestamp;

            var raw = Classify(pts, last);
            Apply(raw, last.UtcTimestamp);
            return _stable;
        }

        // ---- classification of the last 30 s ----

        private sealed class Plane
        {
            public double Lat0, Lon0, Cos;

            public Plane(double lat0, double lon0)
            {
                Lat0 = lat0;
                Lon0 = lon0;
                Cos = Math.Cos(lat0 * Math.PI / 180);
            }

            public double X(double lon) { return (lon - Lon0) * 111320.0 * Cos; }
            public double Y(double lat) { return (lat - Lat0) * 111320.0; }
        }

        private LiveState Classify(List<TrackPoint> pts, TrackPoint last)
        {
            var plane = new Plane(last.Latitude, last.Longitude);
            var first = pts[0];
            var span = Math.Max(1, (last.UtcTimestamp - first.UtcTimestamp).TotalSeconds);
            var net = Dist(plane.X(first.Longitude), plane.Y(first.Latitude), 0, 0);

            // Doppler speed of the last fixes (the Lumia gives none, then the displacement alone decides)
            var doppler = pts.Skip(Math.Max(0, pts.Count - 5)).Where(p => p.SpeedMps.HasValue && p.SpeedMps.Value < 100).Select(p => p.SpeedMps.Value).ToList();
            var dopplerMean = doppler.Count > 0 ? doppler.Average() : -1;
            var speed = Math.Max(net / span, dopplerMean);
            var rate = ClimbRate(pts);   // m per minute

            var s = new LiveState { SpeedKmh = speed * 3.6, ClimbRatePerHour = rate * 60 };
            LastDebug = string.Format(System.Globalization.CultureInfo.InvariantCulture, "net {0:0.0} m / {1:0} s, doppler {2:0.0}, speed {3:0.0}, rate {4:0.0} m/min, pts {5}", net, span, dopplerMean, speed, rate, pts.Count);
            var stationary = net < StationaryNetMeters && (dopplerMean < 0 || dopplerMean < StationaryDopplerMps);
            if (!stationary)
            {
                // stopped just now (arrived at the top, joined the queue): the last 12 s say it before the 30 s window does
                var recent = pts.Where(p => (last.UtcTimestamp - p.UtcTimestamp).TotalSeconds <= 12).ToList();
                if (recent.Count >= 3 && (last.UtcTimestamp - recent[0].UtcTimestamp).TotalSeconds >= 8)
                {
                    var rnet = Dist(plane.X(recent[0].Longitude), plane.Y(recent[0].Latitude), 0, 0);
                    var rdop = recent.Where(p => p.SpeedMps.HasValue && p.SpeedMps.Value < 100).Select(p => p.SpeedMps.Value).ToList();
                    stationary = rnet < 6 && (rdop.Count == 0 || rdop.Average() < StationaryDopplerMps);
                }
            }

            // a queue shuffles forward: slow and level near the bottom station of a lift
            var slow = net / span < QueueMaxSpeed && (dopplerMean < 0 || dopplerMean < QueueMaxSpeed) && Math.Abs(rate) < QueueMaxClimb;
            if (stationary || slow)
            {
                var bottom = NearestStation(plane, last, true);
                if (bottom != null && bottom.Item2 <= StationRadiusMeters)
                {
                    s.SpeedKmh = 0;
                    s.Kind = LiveKind.Queue;
                    s.LiftName = bottom.Item1.Name;
                    return s;
                }
            }

            if (stationary)
            {
                s.SpeedKmh = 0;

                if ((last.UtcTimestamp - _lastLiftUtc).TotalSeconds <= TopStopRecentSeconds)
                {
                    var top = NearestStation(plane, last, false);
                    if (top != null && top.Item2 <= StationRadiusMeters)
                    {
                        s.Kind = LiveKind.TopStop;
                        s.LiftName = top.Item1.Name;
                        return s;
                    }
                }

                s.Kind = LiveKind.Rest;
                return s;
            }

            if (rate >= AscendMetersPerMinute)
            {
                var lift = MatchLift(plane, last, pts);
                if (lift != null)
                {
                    s.Kind = LiveKind.Lift;
                    s.LiftName = lift.Item1.Name;
                    s.Progress = lift.Item2;
                    return s;
                }

                if (speed >= LiftMinSpeed)
                {
                    s.Kind = LiveKind.Lift;   // a lift the resort data does not know (or no resort data)
                    return s;
                }

                s.Kind = LiveKind.Climb;
                return s;
            }

            if (rate <= DescendMetersPerMinute && speed >= RunMinSpeed)
            {
                s.Kind = LiveKind.Run;
                RunName(plane, pts, s);
                return s;
            }

            s.Kind = LiveKind.Transfer;
            return s;
        }

        /// <summary>Slope of the altitude over the window by least squares, m per minute (0 without altitudes).</summary>
        private static double ClimbRate(List<TrackPoint> pts)
        {
            var a = pts.Where(p => p.Altitude.HasValue).ToList();
            if (a.Count < 4) return 0;
            var t0 = a[0].UtcTimestamp;
            double sx = 0, sy = 0, sxx = 0, sxy = 0;
            foreach (var p in a)
            {
                var x = (p.UtcTimestamp - t0).TotalSeconds;
                var y = p.Altitude.Value;
                sx += x; sy += y; sxx += x * x; sxy += x * y;
            }

            var n = a.Count;
            var den = n * sxx - sx * sx;
            if (Math.Abs(den) < 1e-6) return 0;
            return (n * sxy - sx * sy) / den * 60.0;
        }

        // ---- resort data ----

        private Tuple<ResortLiftGeo, double> NearestStation(Plane plane, TrackPoint p, bool bottom)
        {
            if (Resort == null) return null;
            Tuple<ResortLiftGeo, double> best = null;
            foreach (var lift in Resort.Lifts)
            {
                if (lift.Points.Count < 2) continue;
                var pt = bottom ? lift.Points[0] : lift.Points[lift.Points.Count - 1];
                var d = Dist(plane.X(pt[1]), plane.Y(pt[0]), 0, 0);
                if (best == null || d < best.Item2) best = Tuple.Create(lift, d);
            }

            return best;
        }

        /// <summary>The lift whose line the skier is on and travels along (up): the lift and the progress 0..1; null when none.</summary>
        private Tuple<ResortLiftGeo, double> MatchLift(Plane plane, TrackPoint last, List<TrackPoint> pts)
        {
            if (Resort == null) return null;
            var first = pts[0];
            var heading = LiftMatcher.Bearing(plane.X(first.Longitude), plane.Y(first.Latitude), 0, 0);
            Tuple<ResortLiftGeo, double> best = null;
            var bestDist = double.MaxValue;
            foreach (var lift in Resort.Lifts)
            {
                if (lift.Points.Count < 2) continue;
                double total = 0, along = 0, dist = double.MaxValue, segBearing = 0;
                for (var i = 1; i < lift.Points.Count; i++)
                {
                    var x1 = plane.X(lift.Points[i - 1][1]); var y1 = plane.Y(lift.Points[i - 1][0]);
                    var x2 = plane.X(lift.Points[i][1]); var y2 = plane.Y(lift.Points[i][0]);
                    var segLen = Dist(x1, y1, x2, y2);
                    if (segLen < 0.5) continue;
                    var dx = x2 - x1; var dy = y2 - y1;
                    var t = Math.Max(0, Math.Min(1, ((0 - x1) * dx + (0 - y1) * dy) / (segLen * segLen)));
                    var d = Dist(x1 + t * dx, y1 + t * dy, 0, 0);
                    if (d < dist) { dist = d; along = total + t * segLen; segBearing = LiftMatcher.Bearing(x1, y1, x2, y2); }
                    total += segLen;
                }

                if (total < 1 || dist > LiftCorridorMeters) continue;
                if (Math.Abs(LiftMatcher.AngleDiff(heading, segBearing)) > LiftAngleDegrees) continue;
                if (dist < bestDist) { bestDist = dist; best = Tuple.Create(lift, Math.Max(0, Math.Min(1, along / total))); }
            }

            return best;
        }

        private void RunName(Plane plane, List<TrackPoint> pts, LiveState s)
        {
            if (Resort == null) return;
            ResortRunGeo best = null;
            var bestFraction = 0.5;
            foreach (var run in Resort.Runs)
            {
                if (run.Axis.Count < 2) continue;
                var name = (run.Name ?? "").Trim();
                if (GenericRunNames.Contains(name.ToLowerInvariant())) continue;
                var near = 0;
                foreach (var p in pts)
                {
                    var px = plane.X(p.Longitude); var py = plane.Y(p.Latitude);
                    var dist = double.MaxValue;
                    for (var i = 1; i < run.Axis.Count && dist > RunCorridorMeters; i++)
                    {
                        var x1 = plane.X(run.Axis[i - 1][1]); var y1 = plane.Y(run.Axis[i - 1][0]);
                        var x2 = plane.X(run.Axis[i][1]); var y2 = plane.Y(run.Axis[i][0]);
                        var len2 = (x2 - x1) * (x2 - x1) + (y2 - y1) * (y2 - y1);
                        var t = len2 < 1e-6 ? 0 : Math.Max(0, Math.Min(1, ((px - x1) * (x2 - x1) + (py - y1) * (y2 - y1)) / len2));
                        dist = Math.Min(dist, Dist(x1 + t * (x2 - x1), y1 + t * (y2 - y1), px, py));
                    }

                    if (dist <= RunCorridorMeters) near++;
                }

                var fraction = near / (double)pts.Count;
                if (fraction > bestFraction) { bestFraction = fraction; best = run; }
            }

            if (best != null) { s.RunName = best.Name; s.RunDifficulty = best.Difficulty; }
        }

        // ---- the stable state: the same answer twice before switching ----

        private void Apply(LiveState raw, DateTime t)
        {
            if (raw.Kind == LiveKind.Lift) _lastLiftUtc = t;
            var key = raw.Kind + "|" + raw.LiftName;

            if (raw.Kind == _stable.Kind && (raw.LiftName == _stable.LiftName || raw.Kind != LiveKind.Lift && raw.Kind != LiveKind.Queue && raw.Kind != LiveKind.TopStop))
            {
                CopyInto(raw, t);
                _candidate = LiveKind.Unknown;
                _candidateKey = null;
                _candidateCount = 0;
                return;
            }

            // a named lift is unmistakable (on its line, in its direction, climbing): no waiting
            if (raw.Kind == LiveKind.Lift && raw.LiftName != null)
            {
                Promote(raw, t);
                return;
            }

            if (key == _candidateKey)
            {
                _candidateCount++;
            }
            else
            {
                _candidate = raw.Kind;
                _candidateKey = key;
                _candidateCount = 1;
            }

            if (_candidateCount >= 2) Promote(raw, t);
        }

        private void Promote(LiveState raw, DateTime t)
        {
            _stable = raw;
            _stableSince = t;
            _stable.SinceSeconds = 0;
            _candidate = LiveKind.Unknown;
            _candidateKey = null;
            _candidateCount = 0;
        }

        private void CopyInto(LiveState raw, DateTime t)
        {
            raw.SinceSeconds = _stableSince == DateTime.MinValue ? 0 : Math.Max(0, (t - _stableSince).TotalSeconds);
            // keep the name of a run once found (it flickers when the line leaves the corridor in a bend)
            if (raw.Kind == LiveKind.Run && raw.RunName == null && _stable.Kind == LiveKind.Run)
            {
                raw.RunName = _stable.RunName;
                raw.RunDifficulty = _stable.RunDifficulty;
            }

            _stable = raw;
        }

        private static double Dist(double x1, double y1, double x2, double y2)
        {
            var dx = x2 - x1; var dy = y2 - y1;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
