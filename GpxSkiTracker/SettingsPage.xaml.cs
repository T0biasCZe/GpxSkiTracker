using System;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Navigation;
using GpxSkiTracker.Accel;
using GpxSkiTracker.Controls;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    /// <summary>Nastavení (F8): display and accelerometer options. Every change is saved at once.</summary>
    public partial class SettingsPage : PhoneApplicationPage
    {
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private AccelSettings settings = new AccelSettings();
        private bool loading;

        public SettingsPage()
        {
            InitializeComponent();
            NavBar.ItemClicked += NavBar_ItemClicked;
            try { VersionText.Text = "verze " + new AssemblyName(Assembly.GetExecutingAssembly().FullName).Version; }
            catch { VersionText.Text = string.Empty; }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.NavigationMode == NavigationMode.New) TopLevelNavigation.Tidy(NavigationService);
            settings = AccelSettingsStore.Load();
            ShowSettings();
            ShowAccountCard();
            var vm = App.ViewModel;
            LiveAnalysisText.Text = vm.LastLiveAnalysisPoints > 0
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "poslední analýza během záznamu: {0} ms, {1} bodů", vm.LastLiveAnalysisMilliseconds, vm.LastLiveAnalysisPoints)
                : "analýza během záznamu ještě neběžela";
        }

        private void ShowAccountCard()
        {
            if (GpxSkiTracker.Slopes.SlopesAccount.IsSignedIn)
            {
                var p = GpxSkiTracker.Slopes.SlopesAccount.Profile;
                var who = p != null ? p.DisplayName : "přihlášen";
                AccountCardText.Text = who + (GpxSkiTracker.Slopes.SlopesAccount.LocationShare ? " · sdílí polohu" : string.Empty);
            }
            else if (GpxSkiTracker.Slopes.SlopesAccount.Expired)
            {
                AccountCardText.Text = "přihlášení vypršelo, přihlas se znovu";
            }
            else
            {
                AccountCardText.Text = "přihlásit se · přátelé na mapě, sdílení polohy";
            }
        }

        private void AccountCard_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            NavigationService.Navigate(new Uri("/AccountPage.xaml", UriKind.Relative));
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _popover.Close();
            base.OnNavigatedFrom(e);
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen) { _popover.Close(); e.Cancel = true; return; }
            base.OnBackKeyPress(e);
        }

        private void NavBar_ItemClicked(object sender, NavItemEventArgs e)
        {
            switch (e.Item)
            {
                case NavItem.Settings:
                    break;
                default:
                    TopLevelNavigation.Go(NavigationService, e.Item);
                    break;
            }
        }

        private async void Demo_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as System.Windows.Controls.Button;
            if (button != null) button.IsEnabled = false;
            DemoStatus.Text = "načítám…";
            DemoStatus.Visibility = Visibility.Visible;
            try
            {
                var added = await App.ViewModel.ImportDemoTracksAsync();
                DemoStatus.Text = added > 0 ? "Přidáno dnů do deníku: " + added + ". Otevři Deník." : "Ukázkové dny už v deníku jsou.";
            }
            catch (Exception ex)
            {
                DemoStatus.Text = "Nepodařilo se: " + ex.Message;
            }
            finally
            {
                if (button != null) button.IsEnabled = true;
            }
        }

        private void MapSpike_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/MapSpikePage.xaml", UriKind.Relative));
        }

        private void MapStyle_Changed(object sender, EventArgs e)
        {
            if (loading) return;
            AppSettings.MapStyle = MapStyleChoice.SelectedIndex == 1 ? AppSettings.MapStyleTourist : AppSettings.MapStyleWinter;
        }

        private void GpsInterval_Changed(object sender, EventArgs e)
        {
            if (loading) return;
            var i = GpsIntervalChoice.SelectedIndex;
            if (i >= 0 && i < AppSettings.GpsIntervals.Length) AppSettings.GpsIntervalSeconds = AppSettings.GpsIntervals[i];
        }

        private void Analyzer_Changed(object sender, EventArgs e)
        {
            if (loading) return;
            AppSettings.Analyzer = AnalyzerChoice.SelectedIndex == 1 ? AppSettings.AnalyzerOld : AppSettings.AnalyzerNew;
        }

        private void Option_Changed(object sender, EventArgs e)
        {
            if (loading)
            {
                return;
            }

            ReadSettings();
            ShowSettings();
        }

        private void ReadSettings()
        {
            settings.Enabled = EnabledRow.IsOn;
            settings.InputRateHz = InputChoice.SelectedIndex == 1 ? 25 : 50;

            switch (OutputChoice.SelectedIndex)
            {
                case 1: settings.OutputRateHz = 25; break;
                case 2: settings.OutputRateHz = 12.5; break;
                case 3: settings.OutputRateHz = 6.25; break;
                default: settings.OutputRateHz = 0; break;
            }

            settings.Filter = FilterChoice.SelectedIndex == 0 ? AccelFilter.Box : AccelFilter.Triangular;
            settings.StoreStdDev = StdRow.IsOn;
            settings.RecordGyro = GyroRow.IsOn;

            settings.Normalize();
            AccelSettingsStore.Save(settings);
        }

        private void ShowSettings()
        {
            loading = true;
            try
            {
                MapStyleChoice.SelectedIndex = AppSettings.MapStyle == AppSettings.MapStyleTourist ? 1 : 0;
                AnalyzerChoice.SelectedIndex = AppSettings.Analyzer == AppSettings.AnalyzerOld ? 1 : 0;
                GpsIntervalChoice.SelectedIndex = Math.Max(0, Array.IndexOf(AppSettings.GpsIntervals, AppSettings.GpsIntervalSeconds));

                EnabledRow.IsOn = settings.Enabled;
                InputChoice.SelectedIndex = settings.InputRateHz == 25 ? 1 : 0;

                OutputChoice.SelectedIndex = settings.IsRaw ? 0
                    : settings.OutputRateHz == 25 ? 1
                    : settings.OutputRateHz == 12.5 ? 2
                    : settings.OutputRateHz == 6.25 ? 3 : 0;
                OutputChoice.SetOptionEnabled(1, settings.InputRateHz > 25);   // 25 Hz out of 25 Hz in is not a reduction

                FilterChoice.SelectedIndex = settings.Filter == AccelFilter.Box ? 0 : 1;
                StdRow.IsOn = settings.StoreStdDev;
                GyroRow.IsOn = settings.RecordGyro;

                OptionsPanel.Visibility = settings.Enabled ? Visibility.Visible : Visibility.Collapsed;
                FilterPanel.Visibility = settings.IsRaw ? Visibility.Collapsed : Visibility.Visible;
                SummaryText.Text = BuildSummary();
            }
            finally
            {
                loading = false;
            }
        }

        private string BuildSummary()
        {
            var culture = CultureInfo.CurrentCulture;
            var perHour = settings.BytesPerHour / 1000000.0;
            var gyroNote = settings.RecordGyro ? " včetně gyroskopu" : string.Empty;

            if (!settings.Enabled)
            {
                return "Záznam akcelerometru je vypnutý, ukládá se jen jeden snímek s každým bodem GPS.";
            }

            if (settings.IsRaw)
            {
                return string.Format(culture, "Zápis {0} Hz, každé čtení senzoru, {1} B na záznam{3}, asi {2:0.00} MB za hodinu.",
                    settings.InputRateHz, settings.RecordSizeBytes, perHour, gyroNote);
            }

            return string.Format(culture, "Zápis {0} Hz, {1} čtení na blok ({2}), {3} B na záznam{5}, asi {4:0.00} MB za hodinu.",
                settings.OutputRateHz,
                settings.DecimationFactor,
                settings.Filter == AccelFilter.Box ? "box" : "trojúhelníkové vážení",
                settings.RecordSizeBytes,
                perHour,
                gyroNote);
        }
    }
}
