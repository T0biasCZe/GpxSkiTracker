using System;
using System.Collections.Generic;
using System.Linq;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>A piste placed in the local plane of a track.</summary>
    public sealed class RunGeometry
    {
        public ResortRunGeo Source;
        public double[] X, Y;
        public double MinX, MaxX, MinY, MaxY;
    }

    public sealed class RunHit
    {
        public string Name;
        public string Difficulty;
        public double Meters;
        public int FirstIndex;
    }

    /// <summary>Step S10: which pistes a ride followed (the part of its path inside a corridor around the axis of the piste).</summary>
    public static class RunNamer
    {
        public static RunGeometry[] Project(ResortContext resort, PreparedTrack t)
        {
            if (resort == null) return new RunGeometry[0];
            var list = new List<RunGeometry>();
            foreach (var r in resort.Runs)
            {
                if (r.Axis.Count < 2) continue;
                var g = new RunGeometry { Source = r, X = new double[r.Axis.Count], Y = new double[r.Axis.Count] };
                g.MinX = g.MinY = double.MaxValue;
                g.MaxX = g.MaxY = double.MinValue;
                for (var i = 0; i < r.Axis.Count; i++)
                {
                    t.ToPlane(r.Axis[i][0], r.Axis[i][1], out g.X[i], out g.Y[i]);
                    g.MinX = Math.Min(g.MinX, g.X[i]);
                    g.MaxX = Math.Max(g.MaxX, g.X[i]);
                    g.MinY = Math.Min(g.MinY, g.Y[i]);
                    g.MaxY = Math.Max(g.MaxY, g.Y[i]);
                }

                list.Add(g);
            }

            return list.ToArray();
        }

        private static double DistanceToAxis(RunGeometry g, double px, double py)
        {
            var best = double.MaxValue;
            for (var i = 1; i < g.X.Length; i++)
            {
                var dx = g.X[i] - g.X[i - 1];
                var dy = g.Y[i] - g.Y[i - 1];
                var len2 = dx * dx + dy * dy;
                var u = len2 > 0 ? ((px - g.X[i - 1]) * dx + (py - g.Y[i - 1]) * dy) / len2 : 0;
                u = Math.Max(0, Math.Min(1, u));
                var qx = g.X[i - 1] + u * dx - px;
                var qy = g.Y[i - 1] + u * dy - py;
                var d = qx * qx + qy * qy;
                if (d < best) best = d;
            }

            return Math.Sqrt(best);
        }

        /// <summary>The pistes the points a..e followed, in the order they were reached. Pistes with the same name count as one.</summary>
        public static List<RunHit> Hits(PreparedTrack t, RunGeometry[] runs, int a, int e, AnalyzerParameters p)
        {
            var result = new List<RunHit>();
            if (runs.Length == 0 || e <= a) return result;

            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue, path = 0;
            for (var i = a; i <= e; i++)
            {
                minX = Math.Min(minX, t.X[i]); maxX = Math.Max(maxX, t.X[i]);
                minY = Math.Min(minY, t.Y[i]); maxY = Math.Max(maxY, t.Y[i]);
                if (i > a && t.StepDist[i] > 1 && t.T[i] - t.T[i - 1] <= 5) path += t.StepDist[i];
            }

            var tol = p.RunCorridorMeters;
            var byName = new Dictionary<string, RunHit>();
            foreach (var g in runs)
            {
                if (g.MaxX < minX - tol || g.MinX > maxX + tol || g.MaxY < minY - tol || g.MinY > maxY + tol) continue;
                double covered = 0;
                var first = -1;
                var prevIn = false;
                for (var i = a; i <= e; i++)
                {
                    var inside = DistanceToAxis(g, t.X[i], t.Y[i]) <= tol;
                    if (inside && first < 0) first = i;
                    if (inside && prevIn && t.StepDist[i] > 1 && t.T[i] - t.T[i - 1] <= 5) covered += t.StepDist[i];
                    prevIn = inside;
                }

                if (covered <= 0) continue;
                var name = string.IsNullOrEmpty(g.Source.Name) ? "?" : g.Source.Name;
                RunHit hit;
                if (!byName.TryGetValue(name, out hit))
                {
                    hit = new RunHit { Name = name, Difficulty = g.Source.Difficulty, FirstIndex = first };
                    byName[name] = hit;
                }

                hit.Meters += covered;
                hit.FirstIndex = Math.Min(hit.FirstIndex, first);
            }

            foreach (var h in byName.Values)
            {
                if (h.Meters >= p.RunMinCoveredMeters || (path > 0 && h.Meters >= p.RunMinCoveredFraction * path))
                {
                    result.Add(h);
                }
            }

            return result.OrderBy(h => h.FirstIndex).ToList();
        }
    }
}
