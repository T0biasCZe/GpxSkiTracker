using System;

namespace GpxSkiTracker.Analysis.Models
{
    public class SkiRunAnalysisProgress
    {
        public int ProcessedPoints { get; set; }

        public int TotalPoints { get; set; }

        public string StatusText { get; set; }

        public double ProgressPercentage
        {
            get
            {
                if (TotalPoints <= 0)
                {
                    return 0;
                }

                return Math.Max(0, Math.Min(100, (ProcessedPoints * 100.0) / TotalPoints));
            }
        }
    }
}
