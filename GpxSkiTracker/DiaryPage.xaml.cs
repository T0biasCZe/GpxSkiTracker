using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using GpxSkiTracker.Controls;
using GpxSkiTracker.ViewModels;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    /// <summary>
    /// Deník (F5): season summary, the saved days grouped by month (the first row of a month carries the header).
    /// Tap opens the Detail, hold opens the actions (label, export, delete).
    /// </summary>
    public partial class DiaryPage : PhoneApplicationPage
    {
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private ObservableCollection<ArchivedTrackItem> _days = new ObservableCollection<ArchivedTrackItem>();
        private ArchivedTrackItem _actionItem;
        private bool _exporting;

        public DiaryPage()
        {
            InitializeComponent();
            NavBar.ItemClicked += (s, e) => { if (e.Item != NavItem.Diary) NavigateTop(e.Item); };
        }

        private static MainViewModel Vm { get { return App.ViewModel; } }

        private void NavigateTop(NavItem item)
        {
            TopLevelNavigation.Go(NavigationService, item);
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.NavigationMode == NavigationMode.New) TopLevelNavigation.Tidy(NavigationService);
            GpxSkiTracker.Slopes.SlopesSync.StateChanged += Sync_StateChanged;
            Rebuild();
            ShowSyncBar();
            try { await Vm.EnsureArchiveStatsAsync(RefreshSeason); }
            catch { }
            RefreshSeason();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            GpxSkiTracker.Slopes.SlopesSync.StateChanged -= Sync_StateChanged;
            _popover.Close();
            base.OnNavigatedFrom(e);
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen) { _popover.Close(); e.Cancel = true; return; }
            if (ActionsOverlay.Visibility == Visibility.Visible)
            {
                e.Cancel = true;
                if (!_exporting) CloseActions();
                return;
            }
            base.OnBackKeyPress(e);
        }

        // ---- Slopes sync line (only when signed in) ----

        private void Sync_StateChanged(object sender, EventArgs e)
        {
            if (!GpxSkiTracker.Slopes.SlopesSync.IsRunning && _days.Count != Vm.ArchivedTracks.Count(i => i != null && !i.IsLive)) Rebuild();
            ShowSyncBar();
        }

        private void ShowSyncBar()
        {
            var signedIn = GpxSkiTracker.Slopes.SlopesAccount.IsSignedIn;
            SyncBar.Visibility = signedIn ? Visibility.Visible : Visibility.Collapsed;
            if (!signedIn) return;
            var running = GpxSkiTracker.Slopes.SlopesSync.IsRunning;
            SyncButton.IsEnabled = !running;
            SyncProgress.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
            SyncProgress.IsIndeterminate = running && GpxSkiTracker.Slopes.SlopesSync.Progress < 0;
            if (running && GpxSkiTracker.Slopes.SlopesSync.Progress >= 0) SyncProgress.Value = GpxSkiTracker.Slopes.SlopesSync.Progress * 100;
            var status = GpxSkiTracker.Slopes.SlopesSync.Status;
            var last = GpxSkiTracker.Slopes.SlopesSyncSettings.LastSyncUtc;
            SyncText.Text = !string.IsNullOrEmpty(status) ? status
                : last == DateTime.MinValue ? "Slopes: zatím se nesynchronizovalo."
                : "Slopes: naposledy " + last.ToLocalTime().ToString("d. M. H:mm", Cs);
        }

        private async void Sync_Click(object sender, RoutedEventArgs e)
        {
            await GpxSkiTracker.Slopes.SlopesSync.DownloadAsync();
            Rebuild();
            ShowSyncBar();
        }

        private async void Upload_Click(object sender, RoutedEventArgs e)
        {
            var item = _actionItem;
            if (item == null || _exporting) return;
            _exporting = true;
            MenuPanel.IsHitTestVisible = false;
            ActionsStatus.Text = "Nahrávám…";
            try
            {
                ActionsStatus.Text = await GpxSkiTracker.Slopes.SlopesUpload.UploadAsync(item);
                Rebuild();
            }
            finally { _exporting = false; MenuPanel.IsHitTestVisible = true; }
        }

        // ---- list ----

        private void Rebuild()
        {
            var items = Vm.ArchivedTracks.Where(i => i != null && !i.IsLive).OrderByDescending(i => i.StartUtc).ToList();
            var previous = string.Empty;
            foreach (var item in items)
            {
                var key = item.MonthHeaderText;
                item.ShowMonthHeader = key != previous;
                previous = key;
            }

            _days = new ObservableCollection<ArchivedTrackItem>(items);
            DayList.ItemsSource = _days;
            EmptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshSeason();
        }

        private void DayList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var item = DayList.SelectedItem as ArchivedTrackItem;
            if (item == null) return;
            DayList.SelectedItem = null;
            NavigationService.Navigate(new Uri("/DetailPage.xaml?file=" + Uri.EscapeDataString(item.FileName), UriKind.Relative));
        }

        // ---- season summary: the season runs from August to July ----

        private static int SeasonStartYear(DateTime local)
        {
            return local.Month >= 8 ? local.Year : local.Year - 1;
        }

        private void RefreshSeason()
        {
            if (_days.Count == 0) { SeasonBox.Visibility = Visibility.Collapsed; return; }
            var season = SeasonStartYear(_days[0].StartUtc.ToLocalTime());
            var inSeason = _days.Where(d => SeasonStartYear(d.StartUtc.ToLocalTime()) == season).ToList();
            var ski = inSeason.Where(d => RecordingModes.UsesRunAnalysis(d.Mode)).ToList();
            var trips = inSeason.Where(d => !RecordingModes.UsesRunAnalysis(d.Mode)).ToList();

            SeasonTitle.Text = string.Format(Cs, "sezóna {0}/{1:00}", season, (season + 1) % 100);
            SeasonDays.Value = ski.Select(d => d.StartUtc.ToLocalTime().Date).Distinct().Count().ToString(Cs);
            SeasonVertical.Value = ski.Sum(d => d.RunCount > 0 ? d.VerticalMeters : d.DescentMeters).ToString("N0", Cs);
            SeasonRuns.Value = ski.Sum(d => d.RunCount).ToString(Cs);
            SeasonKm.Value = (ski.Sum(d => d.SkiDistanceMeters > 0 ? d.SkiDistanceMeters : d.DistanceMeters) / 1000.0).ToString("0", Cs);   // on skis (runs only) where computed
            if (trips.Count > 0)
            {
                TripsText.Text = string.Format(Cs, "výlety: {0} · {1:0.0} km", trips.Count, trips.Sum(d => d.DistanceMeters) / 1000.0);
                TripsText.Visibility = Visibility.Visible;
            }
            else
            {
                TripsText.Visibility = Visibility.Collapsed;
            }
            SeasonBox.Visibility = Visibility.Visible;
        }

        // ---- actions of one day ----

        private void Row_Hold(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var element = sender as FrameworkElement;
            var item = element != null ? element.DataContext as ArchivedTrackItem : null;
            if (item == null) return;
            e.Handled = true;
            _actionItem = item;
            ActionsTitle.Text = string.IsNullOrWhiteSpace(item.Label) ? item.DayTitleText : item.DayTitleText + " – " + item.Label;
            ActionsStatus.Text = string.Empty;
            ExportAccelButton.IsEnabled = !string.IsNullOrWhiteSpace(item.AccelFileName);
            UploadButton.Visibility = GpxSkiTracker.Slopes.SlopesAccount.IsSignedIn && GpxSkiTracker.Slopes.SlopesUpload.CanUpload(item) ? Visibility.Visible : Visibility.Collapsed;
            MenuPanel.Visibility = Visibility.Visible;
            LabelPanel.Visibility = Visibility.Collapsed;
            ActionsOverlay.Visibility = Visibility.Visible;
        }

        private void CloseActions()
        {
            ActionsOverlay.Visibility = Visibility.Collapsed;
            _actionItem = null;
        }

        private void CloseActions_Click(object sender, RoutedEventArgs e)
        {
            if (!_exporting) CloseActions();
        }

        private void EditLabel_Click(object sender, RoutedEventArgs e)
        {
            if (_actionItem == null) return;
            LabelBox.Text = _actionItem.Label ?? string.Empty;
            MenuPanel.Visibility = Visibility.Collapsed;
            LabelPanel.Visibility = Visibility.Visible;
            LabelBox.Focus();
            LabelBox.SelectAll();
        }

        private void LabelSave_Click(object sender, RoutedEventArgs e)
        {
            if (_actionItem != null) Vm.SetArchivedTrackLabel(_actionItem, LabelBox.Text);
            CloseActions();
        }

        private void ExportGpx_Click(object sender, RoutedEventArgs e) { RunExport(false, true, false); }
        private void ExportXml_Click(object sender, RoutedEventArgs e) { RunExport(true, false, false); }
        private void ExportAccel_Click(object sender, RoutedEventArgs e) { RunExport(false, false, true); }

        private async void RunExport(bool xml, bool gpx, bool accel)
        {
            if (_actionItem == null || _exporting) return;
            _exporting = true;
            MenuPanel.IsHitTestVisible = false;
            ActionsStatus.Text = "Exportuji…";
            try { ActionsStatus.Text = await Vm.ExportArchivedTrackAsync(_actionItem, xml, gpx, accel); }
            finally { _exporting = false; MenuPanel.IsHitTestVisible = true; }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            var item = _actionItem;
            if (item == null) return;
            CloseActions();
            _popover.Show(LayoutRoot, NavBar, "Smazat záznam z " + item.DayTitleText + "? Nepůjde obnovit.", "smazat",
                () =>
                {
                    Vm.DeleteArchivedTrack(item);
                    Rebuild();
                },
                "ponechat", null);
        }
    }
}
