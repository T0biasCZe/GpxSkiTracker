using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.ResortMetadata.Models;
using GpxSkiTracker.Analysis.Services;
using GpxSkiTracker.Analysis.V2;
using GpxSkiTracker.Resorts;

namespace GpxSkiTracker.Analysis
{
    /// <summary>
    /// The one place where the app analyses a track: picks the analyzer by the setting and gives analyzer V2 the lifts and runs of the resort
    /// the track was in (a downloaded one, else the bundled Jasná when the track is there). Safe to call from a background thread.
    /// </summary>
    public static class AnalysisService
    {
        private static readonly object Gate = new object();
        private static readonly Dictionary<string, ResortContext> Cache = new Dictionary<string, ResortContext>();
        private static ResortContext bundledJasna;
        private static ResortDefinition bundledDefinition;
        private static bool bundledTried;

        public static bool UseV2
        {
            get { return AppSettings.Analyzer != AppSettings.AnalyzerOld; }
        }

        /// <summary>
        /// Version of the numbers the current analyzer gives (stored with each diary day; a different one recomputes the day).
        /// V2 = 3 since 2026-11-30: stops no longer swallow slow climbs, slow walking counts in the distance, GPS holes on lifts are bridged.
        /// V2 = 4: impossible heights of a cold GPS dropped, points on the time of the fix (batched fixes were lost).
        /// V2 = 5: the shaking of the phone (accelerometer) in the scores; the diary keeps the km of the runs (SkiDistanceMeters).
        /// </summary>
        public static int Version
        {
            get { return UseV2 ? 5 : 1; }
        }

        /// <summary>mode: what the day was recorded as; a ski touring day expects climbs on skins instead of lifts.</summary>
        public static SkiRunAnalysisResult Analyze(IList<TrackPoint> points, RecordingMode mode, string name, Action<SkiRunAnalysisProgress> progress)
        {
            return Analyze(points, mode, name, progress, null);
        }

        /// <summary>nearCache: kept by the live analysis between its runs over the same day (V2 only).</summary>
        public static SkiRunAnalysisResult Analyze(IList<TrackPoint> points, RecordingMode mode, string name, Action<SkiRunAnalysisProgress> progress, LiftProximityCache nearCache)
        {
            if (!UseV2)
            {
                return new SkiRunAnalyzer().Analyze(points, name, AnalysisOptions.CreateDefault(), progress);
            }

            var analyzer = new SkiRunAnalyzerV2 { Touring = mode == RecordingMode.SkiTouring, NearCache = nearCache };
            try
            {
                analyzer.Resort = ContextFor(points);
            }
            catch (Exception ex)
            {
                // a damaged resort file must not stop the analysis: the movement alone decides then
                System.Diagnostics.Debug.WriteLine("AnalysisService: resort data unavailable: " + ex.Message);
            }

            return analyzer.Analyze(points, name, progress);
        }

        /// <summary>The lifts and runs of every downloaded resort the track touches (a ski area can be several resorts), else the bundled Jasná.</summary>
        public static ResortContext ContextFor(IList<TrackPoint> points)
        {
            if (points == null || points.Count == 0)
            {
                return null;
            }

            var entries = new Dictionary<string, ResortEntry>();
            var step = Math.Max(1, points.Count / 40);
            for (var i = 0; i < points.Count; i += step)
            {
                var entry = ResortService.FindContaining(points[i].Latitude, points[i].Longitude);
                if (entry != null && entry.Downloaded && !entries.ContainsKey(entry.Id))
                {
                    entries[entry.Id] = entry;
                }
            }

            if (entries.Count > 0)
            {
                var merged = new ResortContext { Name = string.Join(", ", entries.Values.Select(e => e.Name).ToArray()) };
                foreach (var entry in entries.Values)
                {
                    var part = ContextOf(entry);
                    if (part == null) continue;
                    merged.Lifts.AddRange(part.Lifts);
                    merged.Runs.AddRange(part.Runs);
                }

                if (merged.Lifts.Count > 0)
                {
                    return merged;
                }
            }

            return BundledJasnaFor(points[points.Count / 2]);
        }

        private static ResortContext ContextOf(ResortEntry entry)
        {
            var key = entry.Id + "|" + entry.DownloadedGeneration;
            lock (Gate)
            {
                ResortContext cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
            }

            var geometry = ResortService.LoadGeometry(entry);
            var context = geometry == null ? null : ResortContextAdapters.FromGeometry(geometry, entry.Name);
            lock (Gate) { Cache[key] = context; }
            return context;
        }

        private static ResortContext BundledJasnaFor(TrackPoint at)
        {
            lock (Gate)
            {
                if (!bundledTried)
                {
                    bundledTried = true;
                    try
                    {
                        bundledDefinition = ResortMetadataLoader.LoadResort("Data/Resorts/jasna.xml");
                        if (bundledDefinition != null) bundledJasna = ResortContextAdapters.FromDefinition(bundledDefinition);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine("AnalysisService: bundled resort: " + ex.Message);
                    }
                }

                var b = bundledDefinition == null ? null : bundledDefinition.Bounds;
                if (bundledJasna == null || b == null || b.TopLeft == null || b.BottomRight == null) return null;
                var inside = at.Latitude <= b.TopLeft.Latitude && at.Latitude >= b.BottomRight.Latitude
                    && at.Longitude >= b.TopLeft.Longitude && at.Longitude <= b.BottomRight.Longitude;
                return inside ? bundledJasna : null;
            }
        }
    }
}
