using System;
using System.Collections.ObjectModel;
using System.Globalization;

namespace GpxSkiTracker.Analysis.Models
{
    public class SkiRunAnalysisResult
    {
        public SkiRunAnalysisResult()
        {
            Sections = new ObservableCollection<SkiSection>();
        }

        public string SourceFileName { get; set; }

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        public int OriginalPointCount { get; set; }

        public int AnalyzedPointCount { get; set; }

        public int DownhillCount { get; set; }

        public int UphillCount { get; set; }

        public int WaitingCount { get; set; }

        public int TransferCount { get; set; }

        public TimeSpan TotalDuration { get; set; }

        public double TotalDistanceMeters { get; set; }

        public ObservableCollection<SkiSection> Sections { get; private set; }

        public string SummaryText
        {
            get
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "Sekcí: {0} | sjezdů: {1} | výjezdů: {2} | čekání: {3} | transferů: {4} | vzdálenost: {5:0.0} m | trvání: {6:hh\\:mm\\:ss}",
                    Sections.Count,
                    DownhillCount,
                    UphillCount,
                    WaitingCount,
                    TransferCount,
                    TotalDistanceMeters,
                    TotalDuration);
            }
        }
    }
}
