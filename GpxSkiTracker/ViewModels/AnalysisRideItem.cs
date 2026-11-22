using System.Windows;
using System.Windows.Media.Imaging;
using GpxSkiTracker.Analysis.Models;

namespace GpxSkiTracker.ViewModels
{
    public class AnalysisRideItem
    {
        public SkiSection Section { get; set; }

        public string TypeText { get; set; }

        public string DurationText { get; set; }

        public BitmapImage IconSource { get; set; }

        public string SummaryText { get; set; }

        public Visibility TargetTextVisibility { get; set; }

        public string TargetText { get; set; }

        public Visibility ViaTextVisibility { get; set; }

        public string ViaText { get; set; }

        public Visibility LiftTextVisibility { get; set; }

        public string LiftText { get; set; }

        public Visibility LiftRouteTextVisibility { get; set; }

        public string LiftRouteText { get; set; }
    }
}
