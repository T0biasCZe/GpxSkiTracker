using System;
using System.Globalization;
using System.Windows;
using System.Windows.Navigation;
using GpxSkiTracker.Accel;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    public partial class SettingsPage : PhoneApplicationPage
    {
        private AccelSettings settings = new AccelSettings();
        private bool loading;

        public SettingsPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            settings = AccelSettingsStore.Load();
            ShowSettings();
        }

        private void Option_Changed(object sender, RoutedEventArgs e)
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
            settings.Enabled = EnabledBox.IsChecked == true;
            settings.InputRateHz = Input25Radio.IsChecked == true ? 25 : 50;

            if (Output25Radio.IsChecked == true)
            {
                settings.OutputRateHz = 25;
            }
            else if (Output125Radio.IsChecked == true)
            {
                settings.OutputRateHz = 12.5;
            }
            else if (Output625Radio.IsChecked == true)
            {
                settings.OutputRateHz = 6.25;
            }
            else
            {
                settings.OutputRateHz = 0;
            }

            settings.Filter = FilterBoxRadio.IsChecked == true ? AccelFilter.Box : AccelFilter.Triangular;
            settings.StoreStdDev = StdDevBox.IsChecked == true;
            settings.RecordGyro = GyroBox.IsChecked == true;

            settings.Normalize();
            AccelSettingsStore.Save(settings);
            AccelSettingsStore.SaveDebugGraph(DebugGraphBox.IsChecked == true);
        }

        private void ShowSettings()
        {
            loading = true;
            try
            {
                EnabledBox.IsChecked = settings.Enabled;
                Input50Radio.IsChecked = settings.InputRateHz == 50;
                Input25Radio.IsChecked = settings.InputRateHz == 25;

                OutputFullRadio.IsChecked = settings.IsRaw;
                Output25Radio.IsChecked = !settings.IsRaw && settings.OutputRateHz == 25;
                Output125Radio.IsChecked = !settings.IsRaw && settings.OutputRateHz == 12.5;
                Output625Radio.IsChecked = !settings.IsRaw && settings.OutputRateHz == 6.25;
                Output25Radio.IsEnabled = settings.InputRateHz > 25;

                FilterBoxRadio.IsChecked = settings.Filter == AccelFilter.Box;
                FilterTriangularRadio.IsChecked = settings.Filter == AccelFilter.Triangular;
                StdDevBox.IsChecked = settings.StoreStdDev;
                GyroBox.IsChecked = settings.RecordGyro;
                DebugGraphBox.IsChecked = AccelSettingsStore.LoadDebugGraph();

                OptionsPanel.IsEnabled = settings.Enabled;
                FilterPanel.IsEnabled = !settings.IsRaw;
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
