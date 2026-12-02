using System;
using System.Collections.Generic;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>
    /// Analysis of a day that is still being recorded, without going through the whole day every time. The sections of the last result that
    /// end before a stable cut are kept; only the points from the cut on are analysed again. The cut is the start of a lift ride or of the
    /// queue before it (or of a climb on skins and the transition before it), at least MinBackSeconds back and before the last MinRunsBack
    /// runs, so whatever later points can still change stays in the part that is analysed again. Pure logic: tested in tools\analyze ("inc").
    /// </summary>
    public sealed class IncrementalDayAnalyzer
    {
        public double MinBackSeconds = 1800;
        public int MinRunsBack = 2;

        private List<SkiSection> _last = new List<SkiSection>();
        private DateTime _firstUtc = DateTime.MinValue;
        private int _count;

        /// <summary>The result of the last call (the whole day).</summary>
        public IList<SkiSection> Last { get { return _last; } }

        /// <summary>How many points the last call analysed (the rest was kept).</summary>
        public int LastAnalyzedCount { get; private set; }

        public void Reset()
        {
            _last = new List<SkiSection>();
            _firstUtc = DateTime.MinValue;
            _count = 0;
        }

        /// <summary>
        /// points: the whole recording so far in time order. analyze: the analysis of a list of points (the part after the cut).
        /// Returns the sections of the whole day; their point indices refer to points.
        /// </summary>
        public List<SkiSection> Analyze(IList<TrackPoint> points, Func<IList<TrackPoint>, IList<SkiSection>> analyze)
        {
            if (points == null || points.Count < 2)
            {
                Reset();
                return new List<SkiSection>();
            }

            if (points[0].UtcTimestamp != _firstUtc || points.Count < _count)
            {
                Reset();   // another recording
            }

            var cutUtc = PlanCut(points[points.Count - 1].UtcTimestamp);
            var cut = 0;
            var frozen = new List<SkiSection>();
            if (cutUtc.HasValue)
            {
                cut = FirstAtOrAfter(points, cutUtc.Value);
                foreach (var s in _last)
                {
                    if (s.StartUtc < cutUtc.Value) frozen.Add(s);
                }

                if (cut <= 0 || cut >= points.Count - 1)
                {
                    cut = 0;
                    frozen.Clear();
                }
            }

            IList<TrackPoint> part;
            if (cut == 0)
            {
                part = points;
            }
            else
            {
                var list = new List<TrackPoint>(points.Count - cut);
                for (var i = cut; i < points.Count; i++) list.Add(points[i]);
                part = list;
            }

            var sections = analyze(part) ?? new List<SkiSection>();
            var result = new List<SkiSection>(frozen.Count + sections.Count);
            result.AddRange(frozen);
            foreach (var s in sections)
            {
                s.StartPointIndex += cut;
                s.EndPointIndex += cut;
                result.Add(s);
            }

            _last = result;
            _firstUtc = points[0].UtcTimestamp;
            _count = points.Count;
            LastAnalyzedCount = part.Count;
            return result;
        }

        /// <summary>The start of the latest lift ride (with its queue) or climb (with its transition) far enough back; null = analyse it all.</summary>
        private DateTime? PlanCut(DateTime lastUtc)
        {
            if (_last.Count == 0) return null;

            var limit = lastUtc.AddSeconds(-MinBackSeconds);
            var runs = 0;
            for (var i = _last.Count - 1; i >= 0; i--)
            {
                if (_last[i].Type != SkiSectionType.Downhill) continue;
                runs++;
                if (runs == MinRunsBack)
                {
                    if (_last[i].StartUtc < limit) limit = _last[i].StartUtc;
                    break;
                }
            }

            if (runs < MinRunsBack) return null;

            for (var i = _last.Count - 1; i >= 1; i--)
            {
                var s = _last[i];
                if (s.StartUtc > limit) continue;
                if (s.Kind != SkiSectionKind.Lift && s.Kind != SkiSectionKind.LiftQueue && s.Kind != SkiSectionKind.Climb && s.Kind != SkiSectionKind.Transition) continue;

                // a ride starts with its queue, a climb with putting the skins on
                var prev = _last[i - 1];
                if ((s.Kind == SkiSectionKind.Lift && prev.Kind == SkiSectionKind.LiftQueue) || (s.Kind == SkiSectionKind.Climb && prev.Kind == SkiSectionKind.Transition))
                {
                    if (i - 1 == 0) return null;
                    return prev.StartUtc;
                }

                return s.StartUtc;
            }

            return null;
        }

        private static int FirstAtOrAfter(IList<TrackPoint> points, DateTime utc)
        {
            int lo = 0, hi = points.Count - 1;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (points[mid].UtcTimestamp < utc) lo = mid + 1;
                else hi = mid;
            }

            return lo;
        }
    }
}
