using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;

/// <summary>Numbers that decide the thresholds of the analyzer (plan chapter 1.1).</summary>
public static class DataReport
{
    private static double Hav(TrackPoint a, TrackPoint b)
    {
        const double R = 6371000.0;
        var p1 = a.Latitude * Math.PI / 180;
        var p2 = b.Latitude * Math.PI / 180;
        var h = Math.Pow(Math.Sin((p2 - p1) / 2), 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Pow(Math.Sin((b.Longitude - a.Longitude) * Math.PI / 360), 2);
        return 2 * R * Math.Asin(Math.Sqrt(h));
    }

    private static string P(List<double> v, params double[] qs)
    {
        if (v.Count == 0) return "-";
        v.Sort();
        return string.Join(" / ", qs.Select(q => v[(int)(q * (v.Count - 1))].ToString("0.#")));
    }

    public static void Print(string name, IList<TrackPoint> pts, IList<int> segmentStarts)
    {
        Console.WriteLine("=== " + name);
        Console.WriteLine("points {0}, span {1:0.0} h, segments {2}", pts.Count, (pts[pts.Count - 1].UtcTimestamp - pts[0].UtcTimestamp).TotalHours, Math.Max(1, segmentStarts.Count));
        var starts = new HashSet<int>(segmentStarts);
        var dt = new List<double>();
        var accs = new List<double>();
        var altStep = new List<double>();
        var gaps = new List<double>();
        var speedJump = 0;
        for (var i = 1; i < pts.Count; i++)
        {
            var d = (pts[i].UtcTimestamp - pts[i - 1].UtcTimestamp).TotalSeconds;
            if (starts.Contains(i)) { gaps.Add(d); continue; }
            dt.Add(d);
            if (d > 0 && d < 30 && Hav(pts[i - 1], pts[i]) / d > 35) speedJump++;
            if (pts[i].Altitude.HasValue && pts[i - 1].Altitude.HasValue && d > 0) altStep.Add(Math.Abs(pts[i].Altitude.Value - pts[i - 1].Altitude.Value) / d);
        }
        foreach (var p in pts) if (p.AccuracyMeters.HasValue) accs.Add(p.AccuracyMeters.Value);
        Console.WriteLine("dt p10/50/90/99 : " + P(dt, .1, .5, .9, .99) + " s;  gaps >5 s {0}, >30 s {1}, >60 s {2}, >300 s {3}", dt.Count(x => x > 5), dt.Count(x => x > 30), dt.Count(x => x > 60), dt.Count(x => x > 300));
        Console.WriteLine("segment breaks {0}, median {1:0} s", gaps.Count, gaps.Count == 0 ? 0 : gaps.OrderBy(x => x).ElementAt(gaps.Count / 2));
        Console.WriteLine("accuracy p50/95/99/max : " + P(accs, .5, .95, .99, 1) + " m;  >30 m {0}, >60 m {1}", accs.Count(x => x > 30), accs.Count(x => x > 60));
        Console.WriteLine("|vertical speed| p50/90/99/99.9 : " + P(altStep, .5, .9, .99, .999) + " m/s;  position jumps >35 m/s {0}", speedJump);
        Console.WriteLine("with speed {0}, with course {1}, repeats {2}", pts.Count(p => p.SpeedMps.HasValue), pts.Count(p => p.CourseDeg.HasValue), pts.Count(p => p.IsRepeat));
        var sp = pts.Where(p => p.SpeedMps.HasValue).Select(p => p.SpeedMps.Value).ToList();
        if (sp.Count > 0) Console.WriteLine("GPS speed p50/90/99/max : " + P(sp, .5, .9, .99, 1) + " m/s");
        Console.WriteLine();
    }
}
