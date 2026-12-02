using System;
using System.Collections.Generic;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.Analysis.V2
{
    public interface ISkiTrackAnalyzer
    {
        string Name { get; }

        SkiRunAnalysisResult Analyze(IList<TrackPoint> points, string sourceName, Action<SkiRunAnalysisProgress> progress);
    }
}
