using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.Services;
using GpxSkiTracker.Analysis.V2;

/// <summary>
/// PC test tool for the run analyzers (docs\analyzer\ANALYZER-V2-PLAN.md, chapter 8).
///   dotnet run -- report [files...]   data report of the tracks (default: every file in data\)
///   dotnet run -- v1 [files...]       sections of the current analyzer
///   dotnet run -- v2 [files...]       sections of analyzer V2
///   dotnet run -- v2t [files...]      the same as a ski touring day
///   dotnet run -- inc [files...]      live analysis replayed every 2 min (only the part after a stable cut), compared with one batch run
///   dotnet run -- vib [files...]      the shaking of the phone (accelerometer) on / off, with and without the resort's lifts
///   dotnet run -- synth               synthetic ski touring day (climbs on skins, transitions, a descent) as resort and as touring day
/// Tracks hold location history of the user: keep them in data\ (ignored by git).
/// </summary>
public static class Program
{
    public static int Main(string[] args)
    {
        var command = args.Length > 0 ? args[0] : "report";
        if (command == "synth")
        {
            Synth();
            return 0;
        }

        var files = args.Skip(1).ToList();
        if (files.Count == 0)
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
            files = Directory.GetFiles(dir).Where(f => f.EndsWith(".gpx") || f.EndsWith(".xml")).OrderBy(f => f).ToList();
        }

        foreach (var file in files)
        {
            List<int> segs;
            var pts = TrackLoader.Load(file, out segs);
            if (command == "report") DataReport.Print(Path.GetFileName(file), pts, segs);
            else if (command == "v1") PrintV1(Path.GetFileName(file), pts);
            else if (command == "perturb") Perturb(Path.GetFileName(file), pts);
            else if (command == "live") Live(Path.GetFileName(file), pts);
            else if (command == "inc") Incremental(Path.GetFileName(file), pts);
            else if (command == "vib") Vibration(Path.GetFileName(file), pts);
            else if (command == "v2" || command == "v2n" || command == "v2t") PrintV2(Path.GetFileName(file), pts, command != "v2n", command == "v2t");
            else { Console.Error.WriteLine("unknown command " + command); return 1; }
        }
        return 0;
    }

    private static void PrintV1(string name, List<TrackPoint> pts)
    {
        var r = new SkiRunAnalyzer().Analyze(pts, name, AnalysisOptions.CreateDefault(), null);
        Console.WriteLine("=== " + name + ": " + r.SummaryText);
        foreach (var s in r.Sections)
            Console.WriteLine("{0,-8} {1:HH:mm:ss}-{2:HH:mm:ss} {3,6:0}s {4,7:0}m {5,6:0}dh", s.TypeText, s.StartUtc, s.EndUtc, s.Duration.TotalSeconds, s.DistanceMeters, s.AltitudeChangeMeters);
    }

    private static void PrintV2(string name, List<TrackPoint> pts, bool useResort, bool touring = false)
    {
        var analyzer = new SkiRunAnalyzerV2 { Touring = touring };
        var resortNames = "none";
        if (useResort)
        {
            var dataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
            analyzer.Resort = ResortLoader.For(pts, dataDir, 6000, out resortNames);
        }

        Console.WriteLine("resort: " + resortNames);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var r = analyzer.Analyze(pts, name, null);
        Console.WriteLine("analysis took {0} ms for {1} points", clock.ElapsedMilliseconds, pts.Count);
        Console.WriteLine("=== " + name + ": " + r.SummaryText);
        var tz = TimeSpan.FromHours(1);
        foreach (var s in r.Sections)
            Console.WriteLine("{0,-10} {1:HH:mm:ss}-{2:HH:mm:ss} {3,6:0}s {4,7:0}m {5,6:0}dh vert {6,4:0} {7,5:0.0}m/s max {8,4:0.0} pause {9:0} {10}", s.Kind, s.StartUtc + tz, s.EndUtc + tz, s.Duration.TotalSeconds, s.DistanceMeters, s.AltitudeChangeMeters, s.VerticalMeters, s.AverageMovingSpeedMetersPerSecond, s.MaxSpeedMetersPerSecond, s.PausedSeconds, (s.LiftName == null ? "" : s.LiftName + (s.LiftMatch == LiftMatchKind.Line ? " (line)" : "")) + (s.RunNames == null ? "" : " [" + string.Join(" > ", s.RunNames) + "]"));
        foreach (var g in r.Sections.Where(x => x.Kind == SkiSectionKind.Lift).GroupBy(x => x.LiftName ?? "(unmatched)").OrderByDescending(g => g.Count()))
            Console.WriteLine("LIFT {0,-34} {1}x, avg ride {2:0} s, queue before: {3} x {4:0} s", g.Key, g.Count(), g.Average(x => x.Duration.TotalSeconds),
                r.Sections.Count(x => x.Kind == SkiSectionKind.LiftQueue && (x.LiftName ?? "(unmatched)") == g.Key),
                r.Sections.Where(x => x.Kind == SkiSectionKind.LiftQueue && (x.LiftName ?? "(unmatched)") == g.Key).Select(x => x.Duration.TotalSeconds).DefaultIfEmpty(0).Average());
        var runs = r.Sections.Where(s => s.Kind == SkiSectionKind.Run).ToList();
        Console.WriteLine("SUMMARY runs {0} vertical {1:0} m, lifts {2}, queue {3:0} min ({4}x), top stops {5}, rest {6:0} min, transfers {7}, nodata {8}", runs.Count, runs.Sum(x => x.VerticalMeters),
            r.Sections.Count(s => s.Kind == SkiSectionKind.Lift), r.Sections.Where(s => s.Kind == SkiSectionKind.LiftQueue).Sum(s => s.Duration.TotalMinutes), r.Sections.Count(s => s.Kind == SkiSectionKind.LiftQueue),
            r.Sections.Count(s => s.Kind == SkiSectionKind.TopStop), r.Sections.Where(s => s.Kind == SkiSectionKind.Rest).Sum(s => s.Duration.TotalMinutes),
            r.Sections.Count(s => s.Type == SkiSectionType.Transfer), r.Sections.Count(s => s.Kind == SkiSectionKind.NoData));
    }

    private static LiveKind Expected(SkiSection s)
    {
        switch (s.Kind)
        {
            case SkiSectionKind.Run: return LiveKind.Run;
            case SkiSectionKind.Lift: return LiveKind.Lift;
            case SkiSectionKind.LiftQueue: return LiveKind.Queue;
            case SkiSectionKind.TopStop: return LiveKind.TopStop;
            case SkiSectionKind.Rest: case SkiSectionKind.Transition: return LiveKind.Rest;
            case SkiSectionKind.Climb: return LiveKind.Climb;
            case SkiSectionKind.Glide: case SkiSectionKind.Walk: return LiveKind.Transfer;
            default: return LiveKind.Unknown;   // no data
        }
    }

    /// <summary>
    /// The live state detector replayed over a day, a step every 10 s with only the past (the last 120 s), compared with the batch analysis of the
    /// whole day: share of time with the same state, and how long after the start of a section the detector said so.
    /// </summary>
    private static void Live(string name, List<TrackPoint> pts)
    {
        var dataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
        string resortNames;
        var resort = ResortLoader.For(pts, dataDir, 6000, out resortNames);
        var batch = new SkiRunAnalyzerV2 { Resort = resort }.Analyze(pts, name, null).Sections.OrderBy(x => x.StartUtc).ToList();
        var detector = new LiveStateDetector { Resort = resort };
        Console.WriteLine("=== " + name + " (resort: " + resortNames + ")");

        var steps = new List<KeyValuePair<DateTime, LiveState>>();
        var debugs = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var t = pts[0].UtcTimestamp.AddSeconds(60);
        var end = pts[pts.Count - 1].UtcTimestamp;
        var idx = 0;
        while (t <= end)
        {
            while (idx + 1 < pts.Count && pts[idx + 1].UtcTimestamp <= t) idx++;
            var tail = new List<TrackPoint>();
            for (var i = idx; i >= 0 && (pts[idx].UtcTimestamp - pts[i].UtcTimestamp).TotalSeconds <= 120; i--) tail.Insert(0, pts[i]);
            if ((t - pts[idx].UtcTimestamp).TotalSeconds > 20) { t = t.AddSeconds(10); continue; }   // no fresh fix: the tile would say "bez GPS", not a state
            var state = detector.Update(tail, t);
            steps.Add(new KeyValuePair<DateTime, LiveState>(t, new LiveState
            {
                Kind = state.Kind, LiftName = state.LiftName, RunName = state.RunName, Progress = state.Progress
            }));
            debugs.Add(detector.LastDebug);
            t = t.AddSeconds(10);
        }
        Console.WriteLine("{0} steps, {1:0.0} ms per step", steps.Count, clock.Elapsed.TotalMilliseconds / Math.Max(1, steps.Count));

        var confusion = new Dictionary<string, int>();
        var total = 0; var same = 0;
        foreach (var step in steps)
        {
            var section = batch.FirstOrDefault(x => x.StartUtc <= step.Key && step.Key <= x.EndUtc);
            if (section == null) continue;
            var expected = Expected(section);
            if (expected == LiveKind.Unknown) continue;
            total++;
            if (step.Value.Kind == expected) same++;
            var key = expected + " -> " + step.Value.Kind;
            if (expected != step.Value.Kind && Environment.GetEnvironmentVariable("LIVE_DEBUG") == expected + ">" + step.Value.Kind)
            {
                var k = steps.IndexOf(step);
                var tz1 = TimeSpan.FromHours(1);
                Console.WriteLine("    {0:HH:mm:ss} batch {1} {2:HH:mm:ss}-{3:HH:mm:ss} | live {4} | {5}", step.Key + tz1, section.Kind, section.StartUtc + tz1, section.EndUtc + tz1, step.Value.Kind, debugs[k]);
            }
            confusion[key] = confusion.ContainsKey(key) ? confusion[key] + 1 : 1;
        }

        Console.WriteLine("agreement {0:0.0} % of {1} steps", 100.0 * same / Math.Max(1, total), total);
        foreach (var c in confusion.OrderByDescending(x => x.Value).Take(14)) Console.WriteLine("  {0,-26} {1}", c.Key, c.Value);

        // latency: the first step inside a section (>= 40 s long) where the detector says the expected thing
        foreach (var kind in new[] { SkiSectionKind.Run, SkiSectionKind.Lift, SkiSectionKind.LiftQueue })
        {
            var lat = new List<double>(); var missed = 0;
            foreach (var section in batch.Where(x => x.Kind == kind && x.Duration.TotalSeconds >= 40))
            {
                var hit = steps.FirstOrDefault(x => x.Key >= section.StartUtc && x.Key <= section.EndUtc && x.Value.Kind == Expected(section));
                if (hit.Value == null) missed++; else lat.Add((hit.Key - section.StartUtc).TotalSeconds);
            }
            Console.WriteLine("latency {0,-10} {1} sections: median {2:0} s, max {3:0} s, never {4}", kind, lat.Count + missed,
                lat.Count == 0 ? 0 : lat.OrderBy(x => x).ElementAt(lat.Count / 2), lat.Count == 0 ? 0 : lat.Max(), missed);
        }

        // names: the lift name said by the detector against the batch name
        var liftSteps = steps.Where(x => x.Value.Kind == LiveKind.Lift).ToList();
        var named = liftSteps.Count(x => x.Value.LiftName != null);
        var rightName = liftSteps.Count(x =>
        {
            var sec = batch.FirstOrDefault(b => b.Kind == SkiSectionKind.Lift && b.StartUtc <= x.Key && x.Key <= b.EndUtc);
            return sec != null && x.Value.LiftName != null && sec.LiftName == x.Value.LiftName;
        });
        Console.WriteLine("lift steps {0}, named {1}, same name as batch {2}", liftSteps.Count, named, rightName);
        var runSteps = steps.Where(x => x.Value.Kind == LiveKind.Run).ToList();
        Console.WriteLine("run steps {0}, with a piste name {1}", runSteps.Count, runSteps.Count(x => x.Value.RunName != null));
    }

    /// <summary>G8: drop 5 % of the points at random (several times); the counts must stay nearly the same.</summary>
    private static void Perturb(string name, List<TrackPoint> pts)
    {
        var dataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
        string ignored;
        var resort = ResortLoader.For(pts, dataDir, 6000, out ignored);
        Console.WriteLine("=== " + name);
        for (var seed = 0; seed < 6; seed++)
        {
            var rnd = new Random(seed);
            var cut = seed == 0 ? pts : pts.Where(p => rnd.NextDouble() >= 0.05).ToList();
            var r = new SkiRunAnalyzerV2 { Resort = resort }.Analyze(cut, name, null);
            Console.WriteLine("seed {0}: runs {1}, lifts {2}, queues {3}, top stops {4}, nodata {5}", seed,
                r.Sections.Count(x => x.Kind == SkiSectionKind.Run), r.Sections.Count(x => x.Kind == SkiSectionKind.Lift),
                r.Sections.Count(x => x.Kind == SkiSectionKind.LiftQueue), r.Sections.Count(x => x.Kind == SkiSectionKind.TopStop),
                r.Sections.Count(x => x.Kind == SkiSectionKind.NoData));
        }
    }

    /// <summary>
    /// A synthetic ski touring day at 1 Hz with a slowly wandering GPS error: 40 min skinning at 0.65 m/s on 25 %, 8 min transition,
    /// 6 min descent, 3 min transition, 20 min skinning at 0.9 m/s with a 90 s stop for breath, 10 min at the top. Expected: two climbs,
    /// transitions around them, one run; nothing of the climbs may become a pause.
    /// </summary>
    private static void Synth()
    {
        foreach (var doppler in new[] { false, true })
        {
            var rnd = new Random(7);
            var pts = new List<TrackPoint>();
            var t0 = new DateTime(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);
            double y = 0, alt = 1200, ex = 0, ey = 0, ez = 0;
            var sec = 0;
            Func<double> gauss = () => Math.Sqrt(-2 * Math.Log(1 - rnd.NextDouble())) * Math.Cos(2 * Math.PI * rnd.NextDouble());
            Action<double, double, int> leg = (speed, grade, seconds) =>
            {
                for (var k = 0; k < seconds; k++)
                {
                    var v = speed > 0 ? Math.Max(0, speed + 0.15 * gauss()) : 0;
                    y += grade >= 0 ? v : -v;
                    alt += v * grade;
                    ex = 0.98 * ex + 0.3 * gauss(); ey = 0.98 * ey + 0.3 * gauss(); ez = 0.97 * ez + 0.6 * gauss();
                    pts.Add(new TrackPoint
                    {
                        Latitude = 47.0 + (y + ey) / 110574.0,
                        Longitude = 12.0 + ex / (111320.0 * Math.Cos(47.0 * Math.PI / 180)),
                        Altitude = Math.Round((alt + ez) * 2) / 2,
                        AccuracyMeters = 5,
                        UtcTimestamp = t0.AddSeconds(sec++),
                        SpeedMps = doppler ? Math.Round(Math.Max(0, v + 0.1 * gauss()) * 4) / 4 : (double?)null,
                        CourseDeg = doppler && v > 0.3 ? (grade >= 0 ? 0 : 180) : (double?)null
                    });
                }
            };
            leg(0.65, 0.25, 40 * 60);
            leg(0, 0, 8 * 60);
            leg(8, -0.30, 6 * 60);
            leg(0, 0, 3 * 60);
            leg(0.9, 0.25, 10 * 60);
            leg(0, 0, 90);
            leg(0.9, 0.25, 10 * 60);
            leg(0, 0, 10 * 60);
            foreach (var touring in new[] { false, true })
            {
                var r = new SkiRunAnalyzerV2 { Touring = touring }.Analyze(pts, "synth", null);
                Console.WriteLine("=== synth{0}{1}: distance {2:0} m (true 2 640 m up + 2 880 m down)", doppler ? " doppler" : "", touring ? " touring" : " resort", r.TotalDistanceMeters);
                foreach (var s in r.Sections)
                    Console.WriteLine("{0,-10} {1:HH:mm:ss} {2,6:0}s {3,7:0}m {4,6:0}dh pause {5:0}", s.Kind, s.StartUtc, s.Duration.TotalSeconds, s.DistanceMeters, s.AltitudeChangeMeters, s.PausedSeconds);
            }
        }
    }

    /// <summary>
    /// The live analysis of the phone replayed: every 120 s of track time the recording so far goes through IncrementalDayAnalyzer (with
    /// the lift-line cache), as the app does after a state change. The final result is compared with one batch run over the whole day.
    /// </summary>
    private static void Incremental(string name, List<TrackPoint> pts)
    {
        var sorted = pts.OrderBy(p => p.UtcTimestamp).ToList();
        string names;
        var dataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
        var resort = ResortLoader.For(sorted, dataDir, 6000, out names);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var batch = new SkiRunAnalyzerV2 { Resort = resort }.Analyze(sorted, name, null).Sections.ToList();
        var batchMs = clock.ElapsedMilliseconds;

        var inc = new IncrementalDayAnalyzer();
        var cache = new LiftProximityCache();
        List<SkiSection> last = null;
        long analyzed = 0, full = 0, ms = 0, worst = 0;
        var steps = 0;
        var t0 = sorted[0].UtcTimestamp;
        var end = sorted[sorted.Count - 1].UtcTimestamp;
        var k = 0;
        for (var t = t0.AddSeconds(120); ; t = t.AddSeconds(120))
        {
            if (t > end) t = end;
            while (k < sorted.Count && sorted[k].UtcTimestamp <= t) k++;
            var prefix = sorted.GetRange(0, k);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            last = inc.Analyze(prefix, part => new SkiRunAnalyzerV2 { Resort = resort, NearCache = cache }.Analyze(part, name, null).Sections);
            sw.Stop();
            ms += sw.ElapsedMilliseconds;
            worst = Math.Max(worst, sw.ElapsedMilliseconds);
            analyzed += inc.LastAnalyzedCount;
            full += prefix.Count;
            steps++;
            if (t == end) break;
        }

        Func<List<SkiSection>, string> sum = list =>
        {
            var runs = list.Where(x => x.Type == SkiSectionType.Downhill).ToList();
            return string.Format("runs {0}, vertical {1:0} m, lifts {2} ({3} named), queues {4}, nodata {5}", runs.Count, runs.Sum(x => x.EffectiveVerticalMeters),
                list.Count(x => x.Kind == SkiSectionKind.Lift), list.Count(x => x.Kind == SkiSectionKind.Lift && x.LiftName != null),
                list.Count(x => x.Kind == SkiSectionKind.LiftQueue), list.Count(x => x.Kind == SkiSectionKind.NoData));
        };

        // seconds of the day where both results give the same kind
        double same = 0, total = 0;
        for (var t = t0; t < end; t = t.AddSeconds(5))
        {
            var a = batch.FirstOrDefault(x => x.StartUtc <= t && x.EndUtc > t);
            var b = last.FirstOrDefault(x => x.StartUtc <= t && x.EndUtc > t);
            if (a == null || b == null) continue;
            total += 5;
            if (a.Kind == b.Kind) same += 5;
        }

        Console.WriteLine("=== " + name);
        Console.WriteLine("batch:       " + sum(batch) + "   (" + batchMs + " ms)");
        Console.WriteLine("incremental: " + sum(last));
        Console.WriteLine("same kind {0:0.0} % of the time; {1} steps analysed {2:0} % of the points a full analysis would ({3} ms in all, worst step {4} ms); cache hits {5} misses {6}",
            100 * same / Math.Max(1, total), steps, 100.0 * analyzed / Math.Max(1, full), ms, worst, cache.Hits, cache.Misses);
    }

    /// <summary>
    /// What the accelerometer adds. Reference: the analysis with the resort's lifts and without the accelerometer. Then the same with it,
    /// and both without the resort (the movement alone decides there, which is where the shaking of the phone should help most).
    /// </summary>
    private static void Vibration(string name, List<TrackPoint> pts)
    {
        if (!pts.Any(p => p.AccelG.HasValue || p.VibrationG.HasValue)) { Console.WriteLine("=== " + name + ": no accelerometer"); return; }
        string names;
        var dataDir = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "data");
        var resort = ResortLoader.For(pts, dataDir, 6000, out names);
        Func<bool, bool, List<SkiSection>> run = (withResort, vib) =>
            new SkiRunAnalyzerV2(new AnalyzerParameters { UseVibration = vib }) { Resort = withResort ? resort : null }.Analyze(pts, name, null).Sections.ToList();
        var reference = run(true, false);
        Func<List<SkiSection>, string> sum = list =>
        {
            var runs = list.Where(x => x.Type == SkiSectionType.Downhill).ToList();
            return string.Format("runs {0,2}, vertical {1,5:0} m, lifts {2,2}, climbs {3}, queues {4,2}", runs.Count, runs.Sum(x => x.EffectiveVerticalMeters),
                list.Count(x => x.Kind == SkiSectionKind.Lift), list.Count(x => x.Kind == SkiSectionKind.Climb), list.Count(x => x.Kind == SkiSectionKind.LiftQueue));
        };
        Func<List<SkiSection>, string> agree = list =>
        {
            double same = 0, total = 0, sameType = 0;
            var t0 = reference[0].StartUtc;
            var t1 = reference[reference.Count - 1].EndUtc;
            for (var t = t0; t < t1; t = t.AddSeconds(5))
            {
                var a = reference.FirstOrDefault(x => x.StartUtc <= t && x.EndUtc > t);
                var b = list.FirstOrDefault(x => x.StartUtc <= t && x.EndUtc > t);
                if (a == null || b == null) continue;
                total += 5;
                if (a.Kind == b.Kind) same += 5;
                if (a.Type == b.Type) sameType += 5;
            }
            return string.Format("same kind {0:0.0} %, same type (run/lift/wait/transfer) {1:0.0} %", 100 * same / Math.Max(1, total), 100 * sameType / Math.Max(1, total));
        };
        Console.WriteLine("=== " + name);
        Console.WriteLine("resort, no accel (reference): " + sum(reference));
        var b1 = run(true, true);
        Console.WriteLine("resort, accel:                " + sum(b1) + " | " + agree(b1));
        var b2 = run(false, false);
        Console.WriteLine("no resort, no accel:          " + sum(b2) + " | " + agree(b2));
        var b3 = run(false, true);
        Console.WriteLine("no resort, accel:             " + sum(b3) + " | " + agree(b3));
    }
}
