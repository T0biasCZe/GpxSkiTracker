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

        // What the recording was for; entries written before the mode existed are Ski (enum value 0).
        public RecordingMode Mode { get; set; }

        // From the Dokončení page (ski modes), in Slopes' terms so the day can go to Slopes as it is (docs\slopes\cards\Q11 4.1 and 5):
        // equipment "ski", "snowboard", "splitboard", "telemark", "other"; snow conditions comma-separated ("groomed,icy"); free notes.
        public string Equipment { get; set; }
        public string SnowConditions { get; set; }
        public string Notes { get; set; }

        // Slopes (docs\ui\ACCOUNT-PLAN.md): the id of this day in the user's Slopes account once it was downloaded from there or uploaded to it.
        // SlopesFromServer = the track came from Slopes (not recorded here); SlopesDeleted = the day was deleted in Slopes later (we keep our copy).
        public string SlopesId { get; set; }
        public string SlopesVersion { get; set; }
        public bool SlopesFromServer { get; set; }
        public bool SlopesDeleted { get; set; }

        [System.Xml.Serialization.XmlIgnore]
        public string SlopesBadgeText
        {
            get
            {
                if (string.IsNullOrEmpty(SlopesId)) return string.Empty;
                if (SlopesDeleted) return "Slopes · smazáno";
                return SlopesFromServer ? "Slopes · stažený" : "Slopes · nahraný";
            }
        }

        [System.Xml.Serialization.XmlIgnore]
        public Visibility SlopesBadgeVisibility
        {
            get { return string.IsNullOrEmpty(SlopesId) ? Visibility.Collapsed : Visibility.Visible; }
        }

        /// <summary>Equipment, snow and notes as one readable block for the Detail page (empty when nothing was entered).</summary>
        [System.Xml.Serialization.XmlIgnore]
        public string DayInfoText
        {
            get
            {
                var parts = new System.Collections.Generic.List<string>();
                var equipment = EquipmentTitle(Equipment);
                if (equipment != null) parts.Add(equipment);
                var snow = SnowText(SnowConditions);
                if (snow != null) parts.Add("sníh: " + snow);
                var text = string.Join(" · ", parts);
                if (!string.IsNullOrWhiteSpace(Notes)) text = (text.Length > 0 ? text + "\n" : string.Empty) + Notes.Trim();
                return text;
            }
        }

        public static string EquipmentTitle(string key)
        {
            switch (key)
            {
                case "ski": return "lyže";
                case "snowboard": return "snowboard";
                case "splitboard": return "splitboard";
                case "telemark": return "telemark";
                case "monoski": return "monoski";
                case "sitski": return "sitski";
                case "snowbike": return "snowbike";
                case "other": return "jiné vybavení";
                default: return null;
            }
        }

        public static string SnowText(string keys)
        {
            if (string.IsNullOrWhiteSpace(keys)) return null;
            var names = new System.Collections.Generic.List<string>();
            foreach (var k in keys.Split(','))
            {
                switch (k.Trim())
                {
                    case "groomed": names.Add("upravený"); break;
                    case "packed": names.Add("ujetý"); break;
                    case "fresh_powder": names.Add("prašan"); break;
                    case "dumping": names.Add("hustě sněží"); break;
                    case "granular": names.Add("firn"); break;
                    case "wet": names.Add("mokrý, těžký"); break;
                    case "icy": names.Add("led"); break;
                    case "thin": names.Add("málo sněhu"); break;
                }
            }
            return names.Count == 0 ? null : string.Join(", ", names);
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

        // ---- numbers of the day, computed once and kept in the archive index (Deník rows and season summary) ----

        public bool StatsReady { get; set; }

        public double DistanceMeters { get; set; }

        public double AscentMeters { get; set; }

        public double DescentMeters { get; set; }

        /// <summary>Sum of the drops of all downhill runs (Ski mode only).</summary>
        public double VerticalMeters { get; set; }

        /// <summary>Distance of the runs alone (no lifts, queues, transfers); 0 when not computed.</summary>
        public double SkiDistanceMeters { get; set; }

        public int RunCount { get; set; }

        /// <summary>Which analyzer produced RunCount and VerticalMeters (AnalysisService.Version: 1 old, 2-3 V2); a different one means the numbers are computed again.</summary>
        public int AnalyzerVersion { get; set; }

        public void RaiseStatsChanged()
        {
            RaisePropertyChanged("DiarySummaryText");
        }

        public void RaiseSlopesChanged()
        {
            RaisePropertyChanged("SlopesBadgeText");
            RaisePropertyChanged("SlopesBadgeVisibility");
        }

        // ---- Deník row ----

        private static readonly System.Globalization.CultureInfo Cs = new System.Globalization.CultureInfo("cs-CZ");

        /// <summary>Set by the Deník page: the first row of a month shows the month header.</summary>
        [System.Xml.Serialization.XmlIgnore]
        public bool ShowMonthHeader
        {
            get { return showMonthHeader; }
            set
            {
                if (showMonthHeader == value) return;
                showMonthHeader = value;
                RaisePropertyChanged("MonthHeaderVisibility");
            }
        }

        private bool showMonthHeader;

        [System.Xml.Serialization.XmlIgnore]
        public Visibility MonthHeaderVisibility
        {
            get { return ShowMonthHeader ? Visibility.Visible : Visibility.Collapsed; }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string MonthHeaderText
        {
            get
            {
                var local = StartUtc.ToLocalTime();
                return Cs.DateTimeFormat.MonthNames[local.Month - 1] + " " + local.Year;
            }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string DayNumberText
        {
            get { return StartUtc.ToLocalTime().Day.ToString(Cs); }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string MonthShortText
        {
            get
            {
                var name = Cs.DateTimeFormat.AbbreviatedMonthNames[StartUtc.ToLocalTime().Month - 1];
                return name.ToUpper(Cs);
            }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string DayTitleText
        {
            get
            {
                var local = StartUtc.ToLocalTime();
                return local.ToString("dddd d. M.", Cs);
            }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string ModeText
        {
            get { return RecordingModes.Title(Mode); }
        }

        [System.Xml.Serialization.XmlIgnore]
        public string DurationShortText
        {
            get
            {
                var d = EndUtc - StartUtc;
                if (d < TimeSpan.Zero) d = TimeSpan.Zero;
                return string.Format(Cs, "{0}:{1:00} h", (int)d.TotalHours, d.Minutes);
            }
        }

        /// <summary>One line for the Deník row: 5:42 h · 38,2 km · 4 120 m ↓ · 11 jízd (GPS logger: 2:10 h · 9,4 km · 320 m ↑).</summary>
        [System.Xml.Serialization.XmlIgnore]
        public string DiarySummaryText
        {
            get
            {
                if (!StatsReady) return DurationShortText;
                var km = (DistanceMeters / 1000.0).ToString("0.0", Cs) + " km";
                if (RecordingModes.UsesRunAnalysis(Mode))
                {
                    if (SkiDistanceMeters > 0) km = (SkiDistanceMeters / 1000.0).ToString("0.0", Cs) + " km";   // on skis
                    var down = (RunCount > 0 ? VerticalMeters : DescentMeters).ToString("N0", Cs) + " m ↓";
                    return DurationShortText + " · " + km + " · " + down + " · " + RunCount.ToString(Cs) + " " + RunWord(RunCount);
                }
                return DurationShortText + " · " + km + " · " + AscentMeters.ToString("N0", Cs) + " m ↑";
            }
        }

        private static string RunWord(int n)
        {
            if (n == 1) return "jízda";
            if (n >= 2 && n <= 4) return "jízdy";
            return "jízd";
        }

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