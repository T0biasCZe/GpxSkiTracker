using System;
using System.ComponentModel;
using System.Windows;

namespace GpxSkiTracker.ViewModels
{
    public class ArchivedTrackItem : INotifyPropertyChanged
    {
        private string label;

        public event PropertyChangedEventHandler PropertyChanged;

        public string FileName { get; set; }

        // User-entered description of the recording, shown in the archive list and used as the GPX track name.
        public string Label
        {
            get { return label; }
            set
            {
                if (label == value)
                {
                    return;
                }

                label = value;
                RaisePropertyChanged("Label");
                RaisePropertyChanged("LabelVisibility");
            }
        }

        public Visibility LabelVisibility
        {
            get { return string.IsNullOrWhiteSpace(label) ? Visibility.Collapsed : Visibility.Visible; }
        }

        private void RaisePropertyChanged(string propertyName)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        // Isolated storage file holding the high-rate accelerometer log of this recording; null when none was recorded.
        public string AccelFileName { get; set; }

        public string ImagePath { get; set; }

        public string DisplayImagePath
        {
            get
            {
                if (string.IsNullOrWhiteSpace(ImagePath))
                {
                    return "/Assets/ApplicationIcon.png";
                }

                return ImagePath.StartsWith("/", StringComparison.Ordinal) ? ImagePath : "/" + ImagePath.TrimStart('/', '\\');
            }
        }

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        public int PointCount { get; set; }
        
        // If true, this ArchivedTrackItem represents the currently running (live) session.
        // Live items are not persisted to disk.
        public bool IsLive { get; set; }

        public string DateText
        {
            get
            {
                if (IsLive)
                {
                    return "Aktuálně probíhá";
                }

                return StartUtc.ToString("yyyy-MM-dd");
            }
        }

        public string DurationText
        {
            get
            {
                var d = EndUtc - StartUtc;
                if (d < TimeSpan.Zero)
                {
                    d = TimeSpan.Zero;
                }

                return string.Format("Délka: {0:00}:{1:00}:{2:00}", (int)d.TotalHours, d.Minutes, d.Seconds);
            }
        }

        public string PointsText
        {
            get { return "Body: " + PointCount; }
        }
    }
}