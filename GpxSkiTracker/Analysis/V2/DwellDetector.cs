using System;
using System.Collections.Generic;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>Step S1: intervals where the skier stays within a small radius for a while (queue, stop at the top, lunch). Time based, so sparse points work.</summary>
    public static class DwellDetector
    {
        /// <summary>Returns [first, last] index pairs (indices of the prepared track), in time order.</summary>
        public static List<int[]> Detect(PreparedTrack t, AnalyzerParameters p)
        {
            var found = new List<int[]>();
            var n = t.Count;
            var i = 0;
            while (i < n)
            {
                double sx = 0, sy = 0;
                var count = 0;
                var end = -1;
                var moving = 0;   // Doppler-moving points in a row at the end of the window
                var runStart = i; // the first of them
                for (var j = i; j < n; j++)
                {
                    if (j > i && (t.GapBefore[j] == GapKind.Bridged || t.GapBefore[j] == GapKind.Hard))
                    {
                        break;
                    }

                    var nx = sx + t.X[j];
                    var ny = sy + t.Y[j];
                    var c = count + 1;
                    var cx = nx / c;
                    var cy = ny / c;
                    var dx = t.X[j] - cx;
                    var dy = t.Y[j] - cy;
                    if (c > 1 && Math.Sqrt(dx * dx + dy * dy) > p.DwellRadiusMeters)
                    {
                        break;
                    }

                    // the receiver says the skier set off: the stop ends before these points. A gap with no movement in between
                    // (sources that store nothing while standing) is the stop itself, so it ends at the first point after the gap.
                    if (j > i && t.GapBefore[j] == GapKind.Stationary)
                    {
                        moving = 0;
                    }

                    if (t.Doppler[j])
                    {
                        if (t.Speed[j] > p.DwellMaxDopplerMps)
                        {
                            if (moving == 0) runStart = j;
                            moving++;
                        }
                        else
                        {
                            moving = 0;
                        }

                        if (moving >= 4)
                        {
                            end = Math.Max(i, t.GapBefore[runStart] == GapKind.Stationary ? runStart : runStart - 1);
                            break;
                        }
                    }

                    sx = nx;
                    sy = ny;
                    count = c;
                    end = j;
                }

                if (end > i && t.T[end] - t.T[i] >= p.DwellMinSeconds && IsStill(t, p, i, end))
                {
                    found.Add(new[] { i, end });
                    i = end + 1;
                }
                else
                {
                    i++;
                }
            }

            // neighbours that are the same stop with a small jitter in between
            var merged = new List<int[]>();
            foreach (var d in found)
            {
                if (merged.Count > 0)
                {
                    var prev = merged[merged.Count - 1];
                    var gap = t.T[d[0]] - t.T[prev[1]];
                    if (gap < 15 && Distance(t, prev, d) < 30)
                    {
                        prev[1] = d[1];
                        continue;
                    }
                }

                merged.Add(d);
            }

            return merged;
        }

        /// <summary>
        /// The circle alone is not enough: steady movement slower than 1.5 m/s stays inside 15 m for 20 s and more (skinning, walking uphill,
        /// a magic carpet). A stop does not drift, the receiver's speed is low and a long stop does not climb.
        /// Everything is weighed by time: some sources (Slopes exports) store no points while standing, so a stop there is a few points of
        /// arriving and leaving around a long gap with no movement. Such a gap is standing, whatever the points around it say.
        /// </summary>
        private static bool IsStill(PreparedTrack t, AnalyzerParameters p, int a, int b)
        {
            var dur = t.T[b] - t.T[a];
            if (dur <= 0) return false;

            // time of each step (k-1 -> k) by what we know about it
            double gapStill = 0, still = 0, moving = 0;
            for (var k = a + 1; k <= b; k++)
            {
                var dt = t.T[k] - t.T[k - 1];
                if (t.GapBefore[k] == GapKind.Stationary) gapStill += dt;
                else if (t.Doppler[k] && t.Speed[k] > p.DwellMaxDopplerMps) moving += dt;
                else if (t.Doppler[k]) still += dt;
            }

            if (gapStill >= 0.5 * dur)
            {
                return true;
            }

            // the receiver's speed says moving for most of the time it is known
            if (still + moving + gapStill >= 0.5 * dur && moving > still + gapStill)
            {
                return false;
            }

            // drift between the first and the last seconds of the stop
            var block = Math.Min(10.0, dur / 4.0);
            double fx = 0, fy = 0, ft = 0, lx = 0, ly = 0, lt = 0;
            int fn = 0, ln = 0;
            for (var k = a; k <= b; k++)
            {
                if (t.T[k] <= t.T[a] + block) { fx += t.X[k]; fy += t.Y[k]; ft += t.T[k]; fn++; }
                if (t.T[k] >= t.T[b] - block) { lx += t.X[k]; ly += t.Y[k]; lt += t.T[k]; ln++; }
            }

            var span = lt / ln - ft / fn;
            if (span <= 1)
            {
                return true;
            }

            var ddx = lx / ln - fx / fn;
            var ddy = ly / ln - fy / fn;
            if (Math.Sqrt(ddx * ddx + ddy * ddy) / span <= p.DwellMaxSpeedMps)
            {
                return true;
            }

            // It drifts. Half a minute of walking out of a cabin or shuffling in a queue stays a stop (the lift or the run around it is fast);
            // it is movement when the same slow progress goes on for a minute before or after (skinning, walking uphill).
            return !SlowProgress(t, p, b, 1) && !SlowProgress(t, p, a, -1);
        }

        /// <summary>The minute after (direction 1) or before (-1) point i moves on at a walking pace.</summary>
        private static bool SlowProgress(PreparedTrack t, AnalyzerParameters p, int i, int direction)
        {
            var k = i;
            while (true)
            {
                var next = k + direction;
                if (next < 0 || next >= t.Count) break;
                var gapAt = direction > 0 ? next : k;
                if (t.GapBefore[gapAt] == GapKind.Hard || t.GapBefore[gapAt] == GapKind.Bridged) break;
                k = next;
                if (Math.Abs(t.T[k] - t.T[i]) >= p.DwellProgressSeconds) break;
            }

            var span = Math.Abs(t.T[k] - t.T[i]);
            if (span < 0.65 * p.DwellProgressSeconds) return false;
            var v = t.Dist(i, k) / span;
            return v > p.DwellMaxSpeedMps && v < p.ClimbMaxSpeedMps;
        }

        private static double Distance(PreparedTrack t, int[] a, int[] b)
        {
            double ax = 0, ay = 0, bx = 0, by = 0;
            for (var i = a[0]; i <= a[1]; i++) { ax += t.X[i]; ay += t.Y[i]; }
            for (var i = b[0]; i <= b[1]; i++) { bx += t.X[i]; by += t.Y[i]; }
            ax /= a[1] - a[0] + 1; ay /= a[1] - a[0] + 1;
            bx /= b[1] - b[0] + 1; by /= b[1] - b[0] + 1;
            return Math.Sqrt((ax - bx) * (ax - bx) + (ay - by) * (ay - by));
        }
    }
}
