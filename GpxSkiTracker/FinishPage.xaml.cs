using System;
using System.ComponentModel;
using System.Globalization;
using System.Collections.Generic;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Navigation;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Controls;
using GpxSkiTracker.ViewModels;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    /// <summary>
    /// Dokončení záznamu (F4): the recording is paused and waits here for the decision. Back returns to the paused recording,
    /// Uložit archives it (with the label), Zahodit throws it away after a confirmation.
    /// </summary>
    public partial class FinishPage : PhoneApplicationPage
    {
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private bool _done;

        // Slopes' snow conditions (docs\slopes\cards\Q11 chapter 5) with our words; at most 4 may be picked, like in Slopes
        private static readonly string[] ConditionKeys = { "groomed", "packed", "fresh_powder", "dumping", "granular", "wet", "icy", "thin" };
        private static readonly string[] ConditionTitles = { "upravený", "ujetý", "prašan", "hustě sněží", "firn, zrnitý", "mokrý, těžký", "led", "málo sněhu" };
        private const int MaxConditions = 4;
        private const string EquipmentKey = "finish.equipment";
        private readonly HashSet<string> _conditions = new HashSet<string>();
        private readonly List<Border> _conditionChips = new List<Border>();
        private string[] _equipmentKeys = new string[0];

        public FinishPage()
        {
            InitializeComponent();
        }

        private static MainViewModel Vm { get { return App.ViewModel; } }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (Vm.TrackingStatus == TrackingSessionStatus.Stopped)
            {
                LeavePage();   // nothing to finish (for instance after a restore)
                return;
            }
            Vm.BeginFinish();
            FillSummary();
            FillDayQuestions();

            // the numbers of the whole day once more, as the diary will compute them; the summary is filled again when they are ready
            Vm.LiveAnalysisCompleted += Vm_LiveAnalysisCompleted;
            Vm.RequestFullLiveAnalysis();
            FillSummary();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            Vm.LiveAnalysisCompleted -= Vm_LiveAnalysisCompleted;
            base.OnNavigatedFrom(e);
        }

        private void Vm_LiveAnalysisCompleted()
        {
            if (!Vm.LiveAnalysisPending) FillSummary();
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen)
            {
                _popover.Close();
                e.Cancel = true;
                return;
            }
            if (!_done) Vm.CancelFinish();   // the recording stays paused and can continue
            base.OnBackKeyPress(e);
        }

        private void FillSummary()
        {
            var samples = Vm.Samples;
            var start = Vm.CurrentSessionStartIndex;
            var st = Vm.LiveStats;
            st.Update(samples, start, DateTime.UtcNow);

            var first = samples.Count > start ? samples[start].UtcTimestamp : DateTime.UtcNow;
            var last = samples.Count > start ? samples[samples.Count - 1].UtcTimestamp : first;
            var total = last - first;
            if (total < TimeSpan.Zero) total = TimeSpan.Zero;
            WhenText.Text = first.ToLocalTime().ToString("dddd d. M. yyyy, H:mm", Cs);

            var ski = RecordingModes.UsesRunAnalysis(Vm.CurrentMode);
            ModeText.Text = RecordingModes.Title(Vm.CurrentMode);
            var avgKmh = st.AverageMovingSpeedMetersPerSecond * 3.6;
            var km = (st.DistanceMeters / 1000.0).ToString("0.0", Cs);

            Set(T1, "čas", FormatTime(total), "");
            if (ski)
            {
                var downhill = Vm.ArchivedTrackAnalysisSections == null
                    ? null
                    : Vm.ArchivedTrackAnalysisSections.Where(x => x.Type == SkiSectionType.Downhill).ToList();
                var runs = downhill != null && downhill.Count > 0;
                var vertical = runs ? downhill.Sum(x => x.EffectiveVerticalMeters) : st.DescentMeters;
                Set(T2, runs ? "vertikála" : "klesání", vertical.ToString("0", Cs), "m");
                Set(T3, "jízdy", runs ? downhill.Count.ToString(Cs) : "–", "");
                if (GpxSkiTracker.Analysis.AnalysisService.UseV2 && Vm.LiveAnalysisPending)
                {
                    Set(T2, "vertikála", "…", "m");
                    Set(T3, "jízdy", "…", "");
                    Set(T4, "na lyžích", "…", "km");
                }
                Set(T4, "na lyžích", runs ? (downhill.Sum(x => x.DistanceMeters) / 1000.0).ToString("0.0", Cs) : "–", "km");
                Set(T5, "max. rychlost", (st.MaxSpeedMetersPerSecond * 3.6).ToString("0", Cs), "km/h");
                Set(T6, "vzdálenost celkem", km, "km");
                T6.Visibility = Visibility.Visible;
            }
            else
            {
                Set(T2, "vzdálenost", km, "km");
                Set(T3, "stoupání", st.AscentMeters.ToString("0", Cs), "m");
                Set(T4, "klesání", st.DescentMeters.ToString("0", Cs), "m");
                Set(T5, "průměrná rychlost", avgKmh.ToString("0.0", Cs), "km/h");
                Set(T6, "max. rychlost", (st.MaxSpeedMetersPerSecond * 3.6).ToString("0", Cs), "km/h");
            }
        }

        // ---- what Slopes asks after a ski day ----

        private void FillDayQuestions()
        {
            var mode = Vm.CurrentMode;
            if (mode != RecordingMode.Ski && mode != RecordingMode.SkiTouring)
            {
                DayPanel.Visibility = Visibility.Collapsed;
                return;
            }

            DayPanel.Visibility = Visibility.Visible;
            _equipmentKeys = mode == RecordingMode.Ski
                ? new[] { "ski", "snowboard", "telemark", "other" }
                : new[] { "ski", "splitboard", "other" };
            EquipmentChoice.Options = mode == RecordingMode.Ski ? "lyže|snowboard|telemark|jiné" : "lyže|splitboard|jiné";
            var last = ReadSetting(EquipmentKey + "." + (int)mode) ?? "ski";
            EquipmentChoice.SelectedIndex = Math.Max(0, Array.IndexOf(_equipmentKeys, last));

            if (_conditionChips.Count == 0)
            {
                for (var i = 0; i < ConditionKeys.Length; i++)
                {
                    var key = ConditionKeys[i];
                    var chip = new Border
                    {
                        BorderThickness = new Thickness(2),
                        Padding = new Thickness(10, 0, 10, 0),
                        Margin = new Thickness(i % 2 == 0 ? 0 : 6, 0, i % 2 == 0 ? 6 : 0, 10),
                        MinHeight = 56,
                        Tag = key,
                        Child = new TextBlock
                        {
                            Text = ConditionTitles[i],
                            Style = (Style)Application.Current.Resources["GstBodyText"],
                            VerticalAlignment = VerticalAlignment.Center,
                            TextTrimming = TextTrimming.WordEllipsis
                        }
                    };
                    Grid.SetColumn(chip, i % 2);
                    Grid.SetRow(chip, i / 2);
                    chip.Tap += Condition_Tap;
                    ConditionsGrid.Children.Add(chip);
                    _conditionChips.Add(chip);
                }
            }
            PaintConditions();
        }

        private void Condition_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var key = (string)((Border)sender).Tag;
            if (_conditions.Contains(key)) _conditions.Remove(key);
            else if (_conditions.Count < MaxConditions) _conditions.Add(key);
            PaintConditions();
        }

        private void PaintConditions()
        {
            var res = Application.Current.Resources;
            var full = _conditions.Count >= MaxConditions;
            foreach (var chip in _conditionChips)
            {
                var on = _conditions.Contains((string)chip.Tag);
                chip.Background = on ? (Brush)res["PhoneAccentBrush"] : (Brush)res["GstSurfaceBrush"];
                chip.BorderBrush = on ? (Brush)res["PhoneAccentBrush"] : (Brush)res["GstLineBrush"];
                chip.Opacity = !on && full ? 0.45 : 1;
            }
        }

        private static string ReadSetting(string key)
        {
            try
            {
                string value;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(key, out value) ? value : null;
            }
            catch { return null; }
        }

        private static void WriteSetting(string key, string value)
        {
            try
            {
                IsolatedStorageSettings.ApplicationSettings[key] = value;
                IsolatedStorageSettings.ApplicationSettings.Save();
            }
            catch { }
        }

        private static void Set(StatTile tile, string label, string value, string unit)
        {
            tile.Visibility = Visibility.Visible;
            tile.Label = label;
            tile.Value = value;
            tile.Unit = unit;
        }

        private static string FormatTime(TimeSpan t)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            var ski = DayPanel.Visibility == Visibility.Visible;
            var equipment = ski && EquipmentChoice.SelectedIndex >= 0 && EquipmentChoice.SelectedIndex < _equipmentKeys.Length
                ? _equipmentKeys[EquipmentChoice.SelectedIndex] : null;
            var conditions = ski ? string.Join(",", ConditionKeys.Where(k => _conditions.Contains(k))) : null;
            var notes = ski ? NotesBox.Text : null;
            if (equipment != null) WriteSetting(EquipmentKey + "." + (int)Vm.CurrentMode, equipment);

            var archived = Vm.StopTrackingAndArchiveCurrentSession(LabelBox.Text);
            if (archived && ski && Vm.ArchivedTracks.Count > 0)
            {
                Vm.SetArchivedTrackDayInfo(Vm.ArchivedTracks[0], equipment, conditions, notes);
            }
            _done = true;
            var notice = archived ? "Záznam je uložený v deníku." : "Záznam se nepodařilo uložit.";
            if (archived && Vm.ArchivedTracks.Count > 0 && GpxSkiTracker.Slopes.SlopesUpload.ShouldUpload(Vm.ArchivedTracks[0]))
            {
                var upload = GpxSkiTracker.Slopes.SlopesUpload.UploadAsync(Vm.ArchivedTracks[0]);
                notice += " Nahrávám do Slopes…";
            }
            RecordPage.Notice = notice;
            LeavePage();
        }

        private void Discard_Click(object sender, RoutedEventArgs e)
        {
            _popover.Show(LayoutRoot, DiscardButton, "Záznam se smaže a nepůjde obnovit.", "zahodit záznam",
                () =>
                {
                    Vm.DiscardCurrentSession();
                    _done = true;
                    RecordPage.Notice = "Záznam byl zahozen.";
                    LeavePage();
                },
                "zpět", null);
        }

        private void LeavePage()
        {
            // not directly inside OnNavigatedTo / a click handler that the navigation is still working on
            Dispatcher.BeginInvoke(() =>
            {
                if (NavigationService.CanGoBack) NavigationService.GoBack();
                else NavigationService.Navigate(new Uri("/RecordPage.xaml", UriKind.Relative));
            });
        }
    }
}
