using System;
using System.Collections.Generic;
using System.Globalization;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>
    /// Analyzer V2 (docs\analyzer\ANALYZER-V2-PLAN.md). V2-1: no resort data yet, so lifts are recognised by the movement alone.
    /// </summary>
    public sealed class SkiRunAnalyzerV2 : ISkiTrackAnalyzer
    {
        private readonly AnalyzerParameters _parameters;

        public SkiRunAnalyzerV2() : this(new AnalyzerParameters())
        {
        }

        public SkiRunAnalyzerV2(AnalyzerParameters parameters)
        {
            _parameters = parameters ?? new AnalyzerParameters();
        }

        /// <summary>Lifts of the resort the track is in; null when unknown (the movement alone decides then).</summary>
        public ResortContext Resort { get; set; }

        /// <summary>A ski touring day: climbs on foot are the normal way up, stops next to them are transitions (skins on or off).</summary>
        public bool Touring { get; set; }

        /// <summary>Optional: remembers the per-point lift-line test between analyses of the same day (live analysis).</summary>
        public LiftProximityCache NearCache { get; set; }

        public string Name
        {
            get { return "V2"; }
        }

        public SkiRunAnalysisResult Analyze(IList<TrackPoint> points, string sourceName, Action<SkiRunAnalysisProgress> progress)
        {
            var result = new SkiRunAnalysisResult
            {
                SourceFileName = sourceName,
                OriginalPointCount = points == null ? 0 : points.Count
            };
            if (points == null || points.Count < 2)
            {
                Report(progress, 0, 0, "Žádná data k analýze.");
                return result;
            }

            Report(progress, 0, points.Count, "Připravuji body…");
            var track = TrackPreparer.Prepare(points, _parameters);
            result.AnalyzedPointCount = track.Count;
            if (track.Count < 2)
            {
                return result;
            }

            result.StartUtc = track.Utc[0];
            result.EndUtc = track.Utc[track.Count - 1];
            result.TotalDuration = result.EndUtc - result.StartUtc;
            result.TotalDistanceMeters = track.PathLength(0, track.Count - 1, _parameters.OdometerStepMeters, _parameters.MaxStepSeconds);

            Report(progress, track.Count / 2, track.Count, "Hledám úseky…");
            var sections = new SectionBuilder(track, _parameters, Resort, Touring) { NearCache = NearCache }.Build();
            foreach (var section in sections)
            {
                result.Sections.Add(section);
                switch (section.Type)
                {
                    case SkiSectionType.Downhill: result.DownhillCount++; break;
                    case SkiSectionType.Uphill: result.UphillCount++; break;
                    case SkiSectionType.Waiting: result.WaitingCount++; break;
                    case SkiSectionType.Transfer: result.TransferCount++; break;
                }
            }

            Report(progress, track.Count, track.Count, string.Format(CultureInfo.InvariantCulture, "Hotovo. Nalezeno {0} sekcí.", sections.Count));
            return result;
        }

        private static void Report(Action<SkiRunAnalysisProgress> progress, int done, int total, string text)
        {
            if (progress != null)
            {
                progress(new SkiRunAnalysisProgress { ProcessedPoints = done, TotalPoints = total, StatusText = text });
            }
        }
    }
}
