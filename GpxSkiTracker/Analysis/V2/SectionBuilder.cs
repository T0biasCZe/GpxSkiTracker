using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>
    /// Steps S4 to S6 and the fallback naming of S8 (no resort data yet): turns the scores and the stops into a gapless list of sections,
    /// checks that every section is plausible, merges what was cut by accident and names the waiting.
    /// </summary>
    public sealed class SectionBuilder
    {
        private sealed class Seg
        {
            public SkiSectionType Type;
            public SkiSectionKind Kind;
            public int A, B;          // indices of the prepared track, both inclusive
            public bool GapOnly;      // A and B are the points around a gap with no data
            public double Paused;     // seconds of standing inside a run
            public int Lift = -1;     // index of the matched lift
            public LiftMatchKind Match;
        }

        private readonly PreparedTrack _t;
        private readonly AnalyzerParameters _p;
        private readonly ResortContext _resort;
        private readonly bool _touring;

        /// <summary>Optional cache of the lift-line test per point (live analysis of the same day again and again).</summary>
        public LiftProximityCache NearCache { get; set; }
        private ActivityScores _scores;
        private LiftGeometry[] _lifts = new LiftGeometry[0];
        private bool[] _near;
        private RunGeometry[] _runs = new RunGeometry[0];

        public SectionBuilder(PreparedTrack track, AnalyzerParameters parameters)
            : this(track, parameters, null)
        {
        }

        public SectionBuilder(PreparedTrack track, AnalyzerParameters parameters, ResortContext resort)
            : this(track, parameters, resort, false)
        {
        }

        /// <summary>touring = a ski touring day: climbs on foot are expected, a lift only where the resort has one.</summary>
        public SectionBuilder(PreparedTrack track, AnalyzerParameters parameters, ResortContext resort, bool touring)
        {
            _t = track;
            _p = parameters;
            _resort = resort;
            _touring = touring;
        }

        public List<SkiSection> Build()
        {
            var n = _t.Count;
            var result = new List<SkiSection>();
            if (n < 2)
            {
                return result;
            }

            _scores = new ActivityScores(n);
            _lifts = LiftMatcher.Project(_resort, _t);
            _runs = RunNamer.Project(_resort, _t);
            _near = _lifts.Length > 0 ? LiftMatcher.NearLift(_t, _lifts, _p, NearCache, ResortKey(_resort)) : null;
            if (_lifts.Length > 0) BridgeLiftGaps();
            var dwells = DwellDetector.Detect(_t, _p);
            var segs = Partition(dwells);

            // quality control and merging repeat until nothing changes: a merge can make an invalid piece valid and the other way round
            for (var round = 0; round < 6; round++)
            {
                MatchAll(segs);
                var changed = Validate(segs);
                changed |= Merge(segs);
                if (!changed) break;
            }

            MatchAll(segs);
            AssignKinds(segs);
            foreach (var seg in segs)
            {
                result.Add(ToSection(seg, segs));
            }

            return result;
        }

        private static string ResortKey(ResortContext r)
        {
            if (r == null) return string.Empty;
            var first = r.Lifts.Count > 0 ? r.Lifts[0].Id : string.Empty;
            return (r.Name ?? string.Empty) + "|" + r.Lifts.Count + "|" + first;
        }

        // ---------- holes in the GPS on a lift ----------

        /// <summary>
        /// A cabin can hide the sky for minutes. A hole whose both ends lie on the line of one lift, further up the line and at the pace of a
        /// lift, is part of the ride, not a section without data.
        /// </summary>
        private void BridgeLiftGaps()
        {
            for (var i = 1; i < _t.Count; i++)
            {
                if (_t.GapBefore[i] != GapKind.Hard) continue;
                var dt = _t.T[i] - _t.T[i - 1];
                if (dt > _p.MaxLiftGapSeconds) continue;
                var dh = _t.Alt[i] - _t.Alt[i - 1];
                if (!double.IsNaN(dh) && dh < -5) continue;
                foreach (var g in _lifts)
                {
                    double b1, a1, b2, a2;
                    var d1 = LiftMatcher.DistanceToLine(g, _t.X[i - 1], _t.Y[i - 1], out b1, out a1);
                    if (d1 > _p.LiftLineToleranceMeters) continue;
                    var d2 = LiftMatcher.DistanceToLine(g, _t.X[i], _t.Y[i], out b2, out a2);
                    if (d2 > _p.LiftLineToleranceMeters || a2 - a1 < 30) continue;
                    var v = (a2 - a1) / dt;
                    if (v >= _p.LiftGapMinSpeedMps && v <= _p.LiftGapMaxSpeedMps)
                    {
                        _t.GapBefore[i] = GapKind.Bridged;
                        break;
                    }
                }
            }
        }

        // ---------- partition ----------

        private List<Seg> Partition(List<int[]> dwells)
        {
            var blocks = new List<Seg>();
            var pos = 0;
            foreach (var d in dwells)
            {
                if (pos < d[0]) AddMovement(blocks, pos, d[0] - 1);
                blocks.Add(new Seg { Type = SkiSectionType.Waiting, A = d[0], B = d[1] });
                pos = d[1] + 1;
            }

            if (pos < _t.Count) AddMovement(blocks, pos, _t.Count - 1);

            // a hole with no recording between two blocks becomes a section of its own
            var segs = new List<Seg>();
            for (var i = 0; i < blocks.Count; i++)
            {
                if (i > 0 && _t.GapBefore[blocks[i].A] == GapKind.Hard)
                {
                    segs.Add(new Seg { Type = SkiSectionType.Unknown, Kind = SkiSectionKind.NoData, A = blocks[i - 1].B, B = blocks[i].A, GapOnly = true });
                }

                segs.Add(blocks[i]);
            }

            return segs;
        }

        private void AddMovement(List<Seg> blocks, int lo, int hi)
        {
            var start = lo;
            for (var i = lo + 1; i <= hi; i++)
            {
                if (_t.GapBefore[i] == GapKind.Hard)
                {
                    ClassifyBlock(blocks, start, i - 1);
                    start = i;
                }
            }

            ClassifyBlock(blocks, start, hi);
        }

        private void ClassifyBlock(List<Seg> blocks, int lo, int hi)
        {
            ActivityScorer.Score(_t, _p, lo, hi, _scores, _near, _touring);
            var cls = new int[hi - lo + 1];   // 0 none, 1 run, 2 lift, 3 climb on foot
            for (var i = lo; i <= hi; i++)
            {
                var best = _p.TentativeScore;
                var c = 0;
                if (_scores.Run[i] >= best) { best = _scores.Run[i]; c = 1; }
                if (_scores.Lift[i] >= best) { best = _scores.Lift[i]; c = 2; }
                if (_scores.Climb[i] >= best) { c = 3; }
                cls[i - lo] = c;
            }

            // a class stays only when its score is confirmed for long enough
            var s = lo;
            while (s <= hi)
            {
                var e = s;
                while (e + 1 <= hi && cls[e + 1 - lo] == cls[s - lo]) e++;
                var c = cls[s - lo];
                if (c != 0 && !IsConfirmed(c, s, e))
                {
                    for (var i = s; i <= e; i++) cls[i - lo] = 0;
                }

                s = e + 1;
            }

            s = lo;
            while (s <= hi)
            {
                var e = s;
                while (e + 1 <= hi && cls[e + 1 - lo] == cls[s - lo]) e++;
                var c = cls[s - lo];
                var seg = new Seg { A = s, B = e };
                switch (c)
                {
                    case 1: seg.Type = SkiSectionType.Downhill; seg.Kind = SkiSectionKind.Run; break;
                    case 2: seg.Type = SkiSectionType.Uphill; seg.Kind = SkiSectionKind.Lift; break;
                    case 3: seg.Type = SkiSectionType.Uphill; seg.Kind = SkiSectionKind.Climb; break;
                    default: seg.Type = SkiSectionType.Transfer; break;
                }

                if (c == 1) TrimRun(seg, blocks);
                else blocks.Add(seg);
                s = e + 1;
            }
        }

        private bool IsConfirmed(int cls, int s, int e)
        {
            double[] score;
            double confirm, seconds;
            if (cls == 1) { score = _scores.Run; confirm = _p.RunConfirmScore; seconds = _p.RunConfirmSeconds; }
            else if (cls == 2) { score = _scores.Lift; confirm = _p.LiftConfirmScore; seconds = _p.LiftConfirmSeconds; }
            else { score = _scores.Climb; confirm = _p.ClimbConfirmScore; seconds = _p.ClimbConfirmSeconds; }

            var coreStart = -1;
            for (var i = s; i <= e + 1; i++)
            {
                var inCore = i <= e && (coreStart >= 0 ? score[i] >= confirm - _p.Hysteresis : score[i] >= confirm);
                if (inCore && coreStart < 0)
                {
                    coreStart = i;
                }
                else if (!inCore && coreStart >= 0)
                {
                    if (_t.T[i - 1] - _t.T[coreStart] >= seconds) return true;
                    coreStart = -1;
                }
            }

            return false;
        }

        /// <summary>The slow beginning and end of a run (getting going, coasting to a stop) is not part of it.</summary>
        private void TrimRun(Seg run, List<Seg> blocks)
        {
            var a = run.A;
            var b = run.B;
            var f = -1;
            for (var i = run.A; i <= run.B; i++)
            {
                if (_t.Speed[i] > 2.5) { f = i; break; }
            }

            if (f < 0)
            {
                run.Type = SkiSectionType.Transfer;
                run.Kind = SkiSectionKind.None;
                blocks.Add(run);
                return;
            }

            var k = f - 1;
            while (k >= run.A && _t.Speed[k] >= 2.0) k--;
            a = k >= run.A ? k : run.A;

            var l = run.B;
            while (l > f && _t.Speed[l] <= 2.5) l--;
            var m = l + 1;
            while (m <= run.B && _t.Speed[m] >= 2.0) m++;
            b = m <= run.B ? m : run.B;

            if (a > run.A) blocks.Add(new Seg { Type = SkiSectionType.Transfer, A = run.A, B = a - 1 });
            blocks.Add(new Seg { Type = run.Type, Kind = run.Kind, A = a, B = b });
            if (b < run.B) blocks.Add(new Seg { Type = SkiSectionType.Transfer, A = b + 1, B = run.B });
        }

        // ---------- measuring ----------

        private double Dur(Seg s)
        {
            var e = End(s);
            return _t.T[e] - _t.T[s.A];
        }

        /// <summary>The last point that belongs to the section: the first point of the next one, unless a hole follows.</summary>
        private int End(Seg s)
        {
            if (s.GapOnly) return s.B;
            var e = s.B + 1;
            return e < _t.Count && _t.GapBefore[e] != GapKind.Hard ? e : s.B;
        }

        private double FirstAlt(int a, int b)
        {
            for (var i = a; i <= b; i++) if (!double.IsNaN(_t.Alt[i])) return _t.Alt[i];
            return double.NaN;
        }

        private double LastAlt(int a, int b)
        {
            for (var i = b; i >= a; i--) if (!double.IsNaN(_t.Alt[i])) return _t.Alt[i];
            return double.NaN;
        }

        private void AltRange(int a, int b, out double min, out double max)
        {
            min = double.NaN;
            max = double.NaN;
            for (var i = a; i <= b; i++)
            {
                var v = _t.Alt[i];
                if (double.IsNaN(v)) continue;
                if (double.IsNaN(min) || v < min) min = v;
                if (double.IsNaN(max) || v > max) max = v;
            }
        }

        private double Path(int a, int b)
        {
            return _t.PathLength(a, b, _p.OdometerStepMeters, _p.MaxStepSeconds);
        }

        private double MaxSpeed(int a, int b)
        {
            double m = 0;
            for (var i = a; i <= b; i++)
            {
                if (_t.Good[i] && _t.Speed[i] > m) m = _t.Speed[i];
            }

            return m;
        }

        // ---------- validity (S5) ----------

        private bool Validate(List<Seg> segs)
        {
            var changed = false;
            foreach (var s in segs)
            {
                if (s.GapOnly || (s.Type != SkiSectionType.Downhill && s.Type != SkiSectionType.Uphill)) continue;
                var e = End(s);
                var dur = Dur(s);
                var chord = _t.Dist(s.A, e);
                var first = FirstAlt(s.A, e);
                var last = LastAlt(s.A, e);
                double min, max;
                AltRange(s.A, e, out min, out max);
                var path = Path(s.A, e);
                var maxSpeed = MaxSpeed(s.A, e);
                var avg = dur > 0 ? path / dur : 0;
                var descent = first - last;
                var range = max - min;
                var valid = true;

                if (s.Kind == SkiSectionKind.Run)
                {
                    valid = dur >= _p.RunMinSeconds && chord >= _p.RunMinChordMeters && !double.IsNaN(descent) && descent > 0
                        && !(descent < 20 && chord < 200)
                        && (maxSpeed > 6 || avg > 3 || descent > 50);
                }
                else if (s.Kind == SkiSectionKind.Lift && s.Match == LiftMatchKind.Stations)
                {
                    // a lift of the resort between its two stations: even a short one counts, if it climbs
                    valid = dur >= 15 && !double.IsNaN(descent) && -descent >= 6;
                }
                else if (s.Kind == SkiSectionKind.Lift && _touring && avg <= _p.ClimbMaxSpeedMps + 0.4)
                {
                    s.Kind = SkiSectionKind.Climb;   // ski touring: a slow climb that no lift of the resort explains is on skins
                    changed = true;
                }
                else if (s.Kind == SkiSectionKind.Lift)
                {
                    var ascent = -descent;
                    if (chord > 100 && ascent >= 25 && path > 0 && ascent / path < 0.15 && maxSpeed <= 2.5 && dur >= 240)
                    {
                        s.Kind = SkiSectionKind.Climb;   // a long, slow, gentle climb is on foot
                        changed = true;
                    }
                    else
                    {
                        var mini = dur <= 60 && (avg > 6 || avg < 0.01);
                        valid = dur >= 20 && !double.IsNaN(range) && range >= 20 && chord >= 100 && !mini;
                    }
                }

                if (s.Kind == SkiSectionKind.Climb)
                {
                    var ascent = -descent;
                    valid = dur >= 20 && !double.IsNaN(range) && (range >= 40 || (range >= 25 && chord >= 60 && maxSpeed <= 3.5 && ascent >= 5));
                }

                if (!valid)
                {
                    s.Type = SkiSectionType.Transfer;
                    s.Kind = SkiSectionKind.None;
                    changed = true;
                }
            }

            return changed;
        }

        // ---------- lifts of the resort (S7) ----------

        private void MatchAll(List<Seg> segs)
        {
            foreach (var s in segs)
            {
                s.Lift = -1;
                s.Match = LiftMatchKind.None;
                if (s.GapOnly || s.Kind != SkiSectionKind.Lift || _lifts.Length == 0) continue;
                var m = LiftMatcher.Match(_t, _lifts, s.A, End(s), _p);
                if (m != null)
                {
                    s.Lift = m.Lift;
                    s.Match = m.Kind;
                }
            }
        }

        // ---------- merging (S6) ----------

        private static bool IsMotion(Seg s)
        {
            return !s.GapOnly && (s.Kind == SkiSectionKind.Run || s.Kind == SkiSectionKind.Lift || s.Kind == SkiSectionKind.Climb);
        }

        private bool Merge(List<Seg> segs)
        {
            var any = false;
            var again = true;
            while (again)
            {
                again = false;
                for (var k = 0; k < segs.Count && !again; k++)
                {
                    var s = segs[k];
                    if (s.GapOnly) continue;

                    // a sliver is absorbed by the neighbour before it, else after it
                    if (Dur(s) < 8 && s.Type != SkiSectionType.Waiting)
                    {
                        if (k > 0 && !segs[k - 1].GapOnly) { segs[k - 1].B = s.B; segs.RemoveAt(k); again = true; }
                        else if (k + 1 < segs.Count && !segs[k + 1].GapOnly) { segs[k + 1].A = s.A; segs.RemoveAt(k); again = true; }
                        if (again) { any = true; continue; }
                    }

                    if (k + 1 < segs.Count)
                    {
                        var next = segs[k + 1];
                        if (!next.GapOnly && s.Type == next.Type && s.Kind == next.Kind && CanJoin(s, next))
                        {
                            s.B = next.B;
                            s.Paused += next.Paused;
                            segs.RemoveAt(k + 1);
                            again = true;
                            any = true;
                            continue;
                        }
                    }

                    if (k + 2 < segs.Count && IsMotion(s))
                    {
                        var mid = segs[k + 1];
                        var c = segs[k + 2];
                        if (!mid.GapOnly && !c.GapOnly && c.Type == s.Type && c.Kind == s.Kind)
                        {
                            // the same action cut in two by something short (a small rise inside a run, a stop of the cable)
                            // (a climb on skins dips under its score for a while: a minute of slow flat walking in between is still the climb)
                            var shortMid = mid.Type != SkiSectionType.Waiting && (Dur(mid) < 15
                                || (s.Kind == SkiSectionKind.Climb && mid.Type == SkiSectionType.Transfer && Dur(mid) < 60 && MovingSpeed(mid) < _p.ClimbMaxSpeedMps
                                    && LastAlt(mid.A, End(mid)) - FirstAlt(mid.A, End(mid)) > -3));
                            // a stop in the middle of a slope (or of a climb, for breath) is a pause, not the end of the run
                            var pause = (s.Kind == SkiSectionKind.Run || s.Kind == SkiSectionKind.Climb) && mid.Type == SkiSectionType.Waiting && Dur(mid) < _p.PauseInsideRunMaxSeconds
                                && Math.Abs(FirstAlt(c.A, End(c)) - LastAlt(s.A, s.B)) < 100;
                            // a lift cut by a stop of a slow drag lift, or by a flat stretch the climb score does not see
                            var liftCut = s.Kind == SkiSectionKind.Lift && IsLiftBridge(s, mid, c);
                            if (liftCut)
                            {
                                s.B = c.B;
                                segs.RemoveRange(k + 1, 2);
                                again = true;
                                any = true;
                                continue;
                            }

                            if (shortMid || pause)
                            {
                                s.Paused += (s.Kind == SkiSectionKind.Run || s.Kind == SkiSectionKind.Climb) && mid.Type == SkiSectionType.Waiting ? Dur(mid) : 0;
                                s.Paused += c.Paused;
                                s.B = c.B;
                                segs.RemoveRange(k + 1, 2);
                                again = true;
                                any = true;
                            }
                        }
                    }
                }
            }

            return any;
        }

        private double Bearing(int a, int b)
        {
            return (Math.Atan2(_t.X[b] - _t.X[a], _t.Y[b] - _t.Y[a]) * 180.0 / Math.PI + 360.0) % 360.0;
        }

        private static double AngleDiff(double a, double b)
        {
            var d = Math.Abs(a - b) % 360.0;
            return d > 180 ? 360 - d : d;
        }

        private double MovingSpeed(Seg s)
        {
            var d = Dur(s);
            return d > 0 ? Path(s.A, End(s)) / d : 0;
        }

        /// <summary>Lift, something short in the middle, lift again, all going the same way: it was one ride.</summary>
        private bool IsLiftBridge(Seg first, Seg mid, Seg last)
        {
            var dur = Dur(mid);
            var e = End(mid);
            if (first.Lift >= 0 && last.Lift >= 0)
            {
                // both ends are known lifts: one ride when it is the same lift, never otherwise
                return first.Lift == last.Lift && dur < 180 && mid.Type != SkiSectionType.Unknown;
            }

            if (mid.Type == SkiSectionType.Waiting)
            {
                // the stop of a slow drag lift; two chained lifts are told apart by their stations later
                return dur < 60 && MovingSpeed(first) < 2.5 && MovingSpeed(last) < 2.5;
            }

            if (mid.Type != SkiSectionType.Transfer || dur >= 120 || e <= mid.A)
            {
                return false;
            }

            var rise = LastAlt(mid.A, e) - FirstAlt(mid.A, e);
            if (double.IsNaN(rise) || rise < -5)
            {
                return false;
            }

            var bearingMid = Bearing(mid.A, e);
            return AngleDiff(bearingMid, Bearing(first.A, End(first))) < 35 && AngleDiff(bearingMid, Bearing(last.A, End(last))) < 35;
        }

        private bool CanJoin(Seg a, Seg b)
        {
            if (a.Type == SkiSectionType.Uphill && a.Lift >= 0 && b.Lift >= 0 && a.Lift != b.Lift)
            {
                return false;   // two different lifts one after another
            }

            if (a.Type == SkiSectionType.Downhill)
            {
                var x = LastAlt(a.A, a.B);
                var y = FirstAlt(b.A, b.B);
                return double.IsNaN(x) || double.IsNaN(y) || Math.Abs(x - y) < 100;
            }

            return true;
        }

        // ---------- naming without resort data (S8 fallback) ----------

        private void AssignKinds(List<Seg> segs)
        {
            for (var k = 0; k < segs.Count; k++)
            {
                var s = segs[k];
                if (s.GapOnly) continue;
                if (s.Type == SkiSectionType.Transfer)
                {
                    var e = End(s);
                    var dur = Math.Max(1, _t.T[e] - _t.T[s.A]);
                    s.Kind = Path(s.A, e) / dur >= _p.GlideMinSpeedMps ? SkiSectionKind.Glide : SkiSectionKind.Walk;
                }
            }

            // shuffling forward in a queue is not a transfer: Waiting, a few metres, Waiting before a lift
            for (var k = 1; k + 1 < segs.Count; k++)
            {
                var s = segs[k];
                if (s.Type != SkiSectionType.Transfer) continue;
                var e = End(s);
                if (segs[k - 1].Type == SkiSectionType.Waiting && segs[k + 1].Type == SkiSectionType.Waiting
                    && Path(s.A, e) <= 40 && _t.T[e] - _t.T[s.A] <= 60)
                {
                    segs[k - 1].B = segs[k + 1].B;
                    segs.RemoveRange(k, 2);
                    k--;
                }
            }

            for (var k = 0; k < segs.Count; k++)
            {
                var s = segs[k];
                if (s.Type != SkiSectionType.Waiting) continue;
                var dur = Dur(s);
                Seg next = null;
                Seg prev = null;
                for (var j = k + 1; j < segs.Count; j++)
                {
                    if (segs[j].Type == SkiSectionType.Transfer && Path(segs[j].A, End(segs[j])) <= 60) continue;
                    next = segs[j];
                    break;
                }

                for (var j = k - 1; j >= 0; j--)
                {
                    if (segs[j].Type == SkiSectionType.Transfer && Path(segs[j].A, End(segs[j])) <= 60) continue;
                    prev = segs[j];
                    break;
                }

                // where the standing happens, measured from the stations of the lifts
                double cx = 0, cy = 0;
                for (var i = s.A; i <= s.B; i++) { cx += _t.X[i]; cy += _t.Y[i]; }
                cx /= s.B - s.A + 1;
                cy /= s.B - s.A + 1;
                int nearBottom = -1, nearTop = -1;
                double dBottom = double.MaxValue, dTop = double.MaxValue;
                foreach (var g in _lifts)
                {
                    var db = Math.Sqrt((cx - g.BottomX) * (cx - g.BottomX) + (cy - g.BottomY) * (cy - g.BottomY));
                    var dt = Math.Sqrt((cx - g.TopX) * (cx - g.TopX) + (cy - g.TopY) * (cy - g.TopY));
                    if (db < dBottom) { dBottom = db; nearBottom = g.Index; }
                    if (dt < dTop) { dTop = dt; nearTop = g.Index; }
                }

                var known = _lifts.Length > 0;
                var nextLift = next != null && next.Kind == SkiSectionKind.Lift;
                var prevLift = prev != null && prev.Kind == SkiSectionKind.Lift;
                var nearClimb = (prev != null && prev.Kind == SkiSectionKind.Climb) || (next != null && next.Kind == SkiSectionKind.Climb);
                if (_touring && nearClimb && dur <= _p.TransitionMaxSeconds)
                {
                    s.Kind = SkiSectionKind.Transition;   // skins on before a climb, off after it
                }
                else if (dur > 600)
                {
                    s.Kind = SkiSectionKind.Rest;
                }
                else if (known && nextLift && dBottom <= _p.QueueRadiusMeters)
                {
                    s.Kind = SkiSectionKind.LiftQueue;
                    s.Lift = next.Lift >= 0 ? next.Lift : nearBottom;
                }
                else if (known && prevLift && dTop <= _p.TopStopRadiusMeters)
                {
                    s.Kind = SkiSectionKind.TopStop;
                    s.Lift = prev.Lift >= 0 ? prev.Lift : nearTop;
                }
                else if (known && dBottom > 150 && dTop > 150)
                {
                    s.Kind = SkiSectionKind.Rest;   // far from every station of the resort
                }
                else if (nextLift)
                {
                    s.Kind = SkiSectionKind.LiftQueue;
                    s.Lift = next.Lift;
                }
                else if (prevLift)
                {
                    s.Kind = SkiSectionKind.TopStop;
                    s.Lift = prev.Lift;
                }
                else
                {
                    s.Kind = SkiSectionKind.Rest;
                }
            }

            // a few steps to the cable belong to the queue, a few steps away from it to the stop at the top
            for (var k = 1; k + 1 < segs.Count; k++)
            {
                var s = segs[k];
                if (s.Type != SkiSectionType.Transfer || Path(s.A, End(s)) > 60) continue;
                if (segs[k - 1].Kind == SkiSectionKind.LiftQueue && segs[k + 1].Kind == SkiSectionKind.Lift)
                {
                    segs[k - 1].B = s.B;
                    segs.RemoveAt(k);
                    k--;
                }
                else if (segs[k - 1].Kind == SkiSectionKind.Lift && segs[k + 1].Kind == SkiSectionKind.TopStop)
                {
                    segs[k + 1].A = s.A;
                    segs.RemoveAt(k);
                    k--;
                }
            }
        }

        // ---------- result ----------

        private SkiSection ToSection(Seg s, List<Seg> all)
        {
            var e = End(s);
            var section = new SkiSection
            {
                Type = s.Type,
                Kind = s.Kind,
                StartUtc = _t.Utc[s.A],
                EndUtc = _t.Utc[e],
                StartPointIndex = _t.Orig[s.A],
                EndPointIndex = _t.Orig[e],
                PointCount = e - s.A + 1,
                PausedSeconds = s.Paused
            };
            if (s.Lift >= 0 && s.Lift < _lifts.Length)
            {
                section.LiftId = _lifts[s.Lift].Source.Id;
                section.LiftName = _lifts[s.Lift].Source.Name;
                section.LiftMatch = s.Kind == SkiSectionKind.Lift ? s.Match : LiftMatchKind.None;
            }

            var dur = (section.EndUtc - section.StartUtc).TotalSeconds;
            var first = FirstAlt(s.A, e);
            var last = LastAlt(s.A, e);
            double min, max;
            AltRange(s.A, e, out min, out max);
            if (s.GapOnly)
            {
                section.DistanceMeters = 0;
                section.AltitudeChangeMeters = double.IsNaN(first) || double.IsNaN(last) ? 0 : last - first;
                return section;
            }

            var path = Path(s.A, e);
            section.DistanceMeters = path;
            section.AltitudeChangeMeters = double.IsNaN(first) || double.IsNaN(last) ? 0 : last - first;
            section.AverageSpeedMetersPerSecond = dur > 0 ? path / dur : 0;
            section.MaxSpeedMetersPerSecond = MaxSpeed(s.A, e);
            if (!double.IsNaN(min) && (s.Kind == SkiSectionKind.Run || s.Kind == SkiSectionKind.Lift || s.Kind == SkiSectionKind.Climb))
            {
                section.VerticalMeters = max - min;
            }

            if (s.Kind == SkiSectionKind.Run && _runs.Length > 0)
            {
                var hits = RunNamer.Hits(_t, _runs, s.A, e, _p);
                if (hits.Count > 0)
                {
                    section.RunNames = hits.Select(h => h.Name).ToList();
                    // a named piste wins over the generic "Connector"
                    var main = hits.Where(h => !string.Equals(h.Name, "Connector", StringComparison.OrdinalIgnoreCase)).OrderByDescending(h => h.Meters).FirstOrDefault()
                        ?? hits.OrderByDescending(h => h.Meters).First();
                    section.RunName = main.Name;
                    section.RunDifficulty = main.Difficulty;
                }
            }

            double w = 0, wv = 0;
            for (var i = s.A + 1; i <= e; i++)
            {
                if (_t.Speed[i] < 1.0 || _t.StepDist[i] <= _p.MinStepMeters || _t.T[i] - _t.T[i - 1] > _p.MaxStepSeconds) continue;
                var weight = _t.StepDist[i] / 2.0;
                w += weight;
                wv += weight * _t.Speed[i];
            }

            section.AverageMovingSpeedMetersPerSecond = w > 0 ? wv / w : 0;
            return section;
        }
    }
}
