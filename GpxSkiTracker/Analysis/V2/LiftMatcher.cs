using System;
using System.Collections.Generic;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>A lift placed in the local plane of a track.</summary>
    public sealed class LiftGeometry
    {
        public int Index;
        public ResortLiftGeo Source;
        public double[] X, Y;
        public double Length;
        public double Bearing;     // bottom to top, degrees
        public double MinX, MinY, MaxX, MaxY;   // bounding box of the line

        public double BottomX { get { return X[0]; } }
        public double BottomY { get { return Y[0]; } }
        public double TopX { get { return X[X.Length - 1]; } }
        public double TopY { get { return Y[Y.Length - 1]; } }
    }

    public sealed class LiftMatch
    {
        public int Lift;
        public LiftMatchKind Kind;
        public int StartIdx, EndIdx;
        public double Score;
    }

    /// <summary>
    /// Remembers which points move along a lift line (the per-point test against every lift is the costly part of the analysis). Used by the
    /// live analysis, which analyses the last part of the day again and again: a point keeps its answer as long as its time, its course
    /// and the resort are the same. Not thread safe: one analysis at a time.
    /// </summary>
    public sealed class LiftProximityCache
    {
        private readonly Dictionary<long, int> _entries = new Dictionary<long, int>();
        private string _resortKey;

        public int Hits, Misses;

        internal void UseResort(string key)
        {
            if (key == _resortKey && _entries.Count < 200000) return;
            _entries.Clear();
            _resortKey = key;
        }

        // value: course rounded to a degree (or -1 when not moving) * 2 + near
        internal bool TryGet(long ticks, int course, out bool near)
        {
            int v;
            if (_entries.TryGetValue(ticks, out v) && v >> 1 == course)
            {
                near = (v & 1) == 1;
                Hits++;
                return true;
            }

            near = false;
            Misses++;
            return false;
        }

        internal void Set(long ticks, int course, bool near)
        {
            _entries[ticks] = course * 2 + (near ? 1 : 0);
        }
    }

    /// <summary>Step S7: which lift a piece of the track rode (bottom and top station, direction, or the line itself).</summary>
    public static class LiftMatcher
    {
        public static LiftGeometry[] Project(ResortContext resort, PreparedTrack t)
        {
            if (resort == null) return new LiftGeometry[0];
            var list = new List<LiftGeometry>();
            foreach (var l in resort.Lifts)
            {
                var g = new LiftGeometry { Index = list.Count, Source = l, X = new double[l.Points.Count], Y = new double[l.Points.Count] };
                for (var i = 0; i < l.Points.Count; i++) t.ToPlane(l.Points[i][0], l.Points[i][1], out g.X[i], out g.Y[i]);
                for (var i = 1; i < g.X.Length; i++) g.Length += Math.Sqrt((g.X[i] - g.X[i - 1]) * (g.X[i] - g.X[i - 1]) + (g.Y[i] - g.Y[i - 1]) * (g.Y[i] - g.Y[i - 1]));
                g.Bearing = Bearing(g.BottomX, g.BottomY, g.TopX, g.TopY);
                g.MinX = g.MaxX = g.X[0];
                g.MinY = g.MaxY = g.Y[0];
                for (var i = 1; i < g.X.Length; i++)
                {
                    g.MinX = Math.Min(g.MinX, g.X[i]); g.MaxX = Math.Max(g.MaxX, g.X[i]);
                    g.MinY = Math.Min(g.MinY, g.Y[i]); g.MaxY = Math.Max(g.MaxY, g.Y[i]);
                }

                list.Add(g);
            }

            return list.ToArray();
        }

        public static double Bearing(double x1, double y1, double x2, double y2)
        {
            return (Math.Atan2(x2 - x1, y2 - y1) * 180.0 / Math.PI + 360.0) % 360.0;
        }

        public static double AngleDiff(double a, double b)
        {
            var d = Math.Abs(a - b) % 360.0;
            return d > 180 ? 360 - d : d;
        }

        /// <summary>Distance of a point from a polyline; also the direction of the nearest segment.</summary>
        public static double DistanceToLine(LiftGeometry g, double px, double py, out double segmentBearing, out double along)
        {
            var best = double.MaxValue;
            segmentBearing = 0;
            along = 0;
            double acc = 0;
            for (var i = 1; i < g.X.Length; i++)
            {
                var dx = g.X[i] - g.X[i - 1];
                var dy = g.Y[i] - g.Y[i - 1];
                var len2 = dx * dx + dy * dy;
                var len = Math.Sqrt(len2);
                var u = len2 > 0 ? ((px - g.X[i - 1]) * dx + (py - g.Y[i - 1]) * dy) / len2 : 0;
                var uc = Math.Max(0, Math.Min(1, u));
                var qx = g.X[i - 1] + uc * dx;
                var qy = g.Y[i - 1] + uc * dy;
                var d = Math.Sqrt((px - qx) * (px - qx) + (py - qy) * (py - qy));
                if (d < best)
                {
                    best = d;
                    segmentBearing = Bearing(g.X[i - 1], g.Y[i - 1], g.X[i], g.Y[i]);
                    along = acc + uc * len;
                }

                acc += len;
            }

            return best;
        }

        /// <summary>Points that move along a lift line in the direction of that lift (bottom to top).</summary>
        public static bool[] NearLift(PreparedTrack t, LiftGeometry[] lifts, AnalyzerParameters p)
        {
            return NearLift(t, lifts, p, null, null);
        }

        /// <summary>The same with a cache of earlier answers (resortKey names the lifts; another key empties the cache).</summary>
        public static bool[] NearLift(PreparedTrack t, LiftGeometry[] lifts, AnalyzerParameters p, LiftProximityCache cache, string resortKey)
        {
            const double Corridor = 30;
            var near = new bool[t.Count];
            if (lifts.Length == 0) return near;
            if (cache != null) cache.UseResort(resortKey);
            for (var i = 0; i < t.Count; i++)
            {
                if (t.Speed[i] <= 1.0 || double.IsNaN(t.Course[i])) continue;
                var course = (int)Math.Round(t.Course[i]);
                var ticks = t.Utc[i].Ticks;
                bool cached;
                if (cache != null && cache.TryGet(ticks, course, out cached))
                {
                    near[i] = cached;
                    continue;
                }

                var x = t.X[i];
                var y = t.Y[i];
                foreach (var g in lifts)
                {
                    if (x < g.MinX - Corridor || x > g.MaxX + Corridor || y < g.MinY - Corridor || y > g.MaxY + Corridor) continue;
                    double sb, along;
                    var d = DistanceToLine(g, x, y, out sb, out along);
                    if (d <= Corridor && AngleDiff(t.Course[i], sb) <= 35)
                    {
                        near[i] = true;
                        break;
                    }
                }

                if (cache != null) cache.Set(ticks, course, near[i]);
            }

            return near;
        }

        /// <summary>The best lift for the piece a..e of the track, or null.</summary>
        public static LiftMatch Match(PreparedTrack t, LiftGeometry[] lifts, int a, int e, AnalyzerParameters p)
        {
            if (lifts.Length == 0 || e <= a) return null;
            var mid = (a + e) / 2;
            LiftMatch best = null;
            LiftMatch bestLine = null;
            foreach (var g in lifts)
            {
                // closest approach to the bottom station in the first half and to the top station in the second half
                int iS = a, iE = e;
                double dS = double.MaxValue, dE = double.MaxValue;
                for (var i = a; i <= mid; i++)
                {
                    var d = Dist(t.X[i], t.Y[i], g.BottomX, g.BottomY);
                    if (d < dS) { dS = d; iS = i; }
                }

                for (var i = mid; i <= e; i++)
                {
                    var d = Dist(t.X[i], t.Y[i], g.TopX, g.TopY);
                    if (d < dE) { dE = d; iE = i; }
                }

                if (iE > iS)
                {
                    var brg = Bearing(t.X[iS], t.Y[iS], t.X[iE], t.Y[iE]);
                    var straight = AngleDiff(brg, g.Bearing) < p.LiftAzimuthDegrees || (g.Length < 150 && dS < 0.5 * g.Length && dE < 0.5 * g.Length);
                    var bottomOk = dS < p.LiftBottomMeters;
                    if (!bottomOk && dS < p.LiftBottomLooseMeters && g.Length >= 150)
                    {
                        // a bit farther away, but straight in front of the station
                        var ax = g.TopX - g.BottomX;
                        var ay = g.TopY - g.BottomY;
                        var px = t.X[iS] - g.BottomX;
                        var py = t.Y[iS] - g.BottomY;
                        var along = (px * ax + py * ay) / g.Length;
                        var side = Math.Abs(px * ay - py * ax) / g.Length;
                        bottomOk = along > 0 && side < 12;
                    }

                    // The ride has to end ON the line of this lift. At the top station, or earlier when the lift runs only part of its length
                    // (not enough snow): a long lift passes the top of a short one next to it but does not end on its line.
                    var startFar = Dist(t.X[a], t.Y[a], g.BottomX, g.BottomY);
                    var endFar = Dist(t.X[e], t.Y[e], g.TopX, g.TopY);
                    double endBearing, endAlong;
                    var endOnLine = DistanceToLine(g, t.X[e], t.Y[e], out endBearing, out endAlong);
                    var endOk = endOnLine <= p.LiftTopMeters && (dE < p.LiftTopMeters || endAlong >= 0.3 * g.Length);
                    if (bottomOk && endOk && straight && startFar <= p.LiftEndSlackMeters)
                    {
                        var score = dS + endFar + 0.5 * startFar;   // the lift whose top is reached ranks first
                        if (best == null || score < best.Score)
                        {
                            best = new LiftMatch { Lift = g.Index, Kind = LiftMatchKind.Stations, StartIdx = iS, EndIdx = iE, Score = score };
                        }

                        continue;
                    }
                }

                // along the line without both stations (the recording began on the lift, a piece of the ride)
                var inside = 0;
                var count = 0;
                for (var i = a; i <= e; i++)
                {
                    double sb, along;
                    count++;
                    if (DistanceToLine(g, t.X[i], t.Y[i], out sb, out along) <= p.LiftLineToleranceMeters) inside++;
                }

                var frac = count > 0 ? (double)inside / count : 0;
                var chord = Dist(t.X[a], t.Y[a], t.X[e], t.Y[e]);
                if (frac >= 0.7 && chord >= 60 && AngleDiff(Bearing(t.X[a], t.Y[a], t.X[e], t.Y[e]), g.Bearing) < 25)
                {
                    if (bestLine == null || frac > bestLine.Score)
                    {
                        bestLine = new LiftMatch { Lift = g.Index, Kind = LiftMatchKind.Line, StartIdx = a, EndIdx = e, Score = frac };
                    }
                }
            }

            return best ?? bestLine;
        }

        private static double Dist(double x1, double y1, double x2, double y2)
        {
            return Math.Sqrt((x1 - x2) * (x1 - x2) + (y1 - y2) * (y1 - y2));
        }
    }
}
