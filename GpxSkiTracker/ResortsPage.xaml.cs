using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using GpxSkiTracker.Controls;
using GpxSkiTracker.Resorts;
using Microsoft.Phone.Controls;
using Windows.Devices.Geolocation;

namespace GpxSkiTracker
{
    /// <summary>One row of the resort list.</summary>
    public sealed class ResortRow
    {
        public ResortEntry Entry { get; set; }
        public string Name { get { return Entry.Name; } }
        public string Subtitle { get; set; }
        public string StatusText { get; set; }
        public Visibility StatusVisibility { get { return string.IsNullOrEmpty(StatusText) ? Visibility.Collapsed : Visibility.Visible; } }
    }

    /// <summary>Střediska (F7): known resorts (downloaded first, then by distance), search by name, finding the resorts around you.</summary>
    public partial class ResortsPage : PhoneApplicationPage
    {
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");
        private double? _lat, _lon;
        private bool _busy;

        public ResortsPage()
        {
            InitializeComponent();
            NavBar.ItemClicked += (s, e) => { if (e.Item != NavItem.Resorts) TopLevelNavigation.Go(NavigationService, e.Item); };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (e.NavigationMode == NavigationMode.New) TopLevelNavigation.Tidy(NavigationService);
            ResortService.Changed += Service_Changed;
            Rebuild();
            var ignored = LocateAsync(false);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            ResortService.Changed -= Service_Changed;
            base.OnNavigatedFrom(e);
        }

        private void Service_Changed(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke((Action)Rebuild);
        }

        private static string Fold(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            // search without diacritics (the platform has no String.Normalize): the letters of Czech, Slovak and Polish names
            const string from = "áäčďéěíĺľňóôöŕřšťúůüýžąćęłńśźż";
            const string to = "aacdeeillnooorrstuuuyzacelnszz";
            var chars = s.ToLowerInvariant().ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                var k = from.IndexOf(chars[i]);
                if (k >= 0) chars[i] = to[k];
            }
            return new string(chars);
        }

        private void Rebuild()
        {
            var query = Fold(SearchBox.Text.Trim());
            IEnumerable<ResortEntry> items = ResortService.Index;
            if (query.Length > 0)
            {
                // by name, plus whatever the server returned for exactly this text (it may match something other than the name)
                var serverHits = Fold(_searchedOnServer) == query ? _serverIds : new HashSet<string>();
                items = items.Where(r => Fold(r.Name).Contains(query) || serverHits.Contains(r.Id));
            }
            var lat = _lat; var lon = _lon;
            var rows = items
                .OrderByDescending(r => r.Downloaded)
                .ThenBy(r => lat.HasValue ? r.DistanceMetersTo(lat.Value, lon.Value) : 0)
                .ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
                .Take(200)
                .Select(r => MakeRow(r, lat, lon)).ToList();
            List.ItemsSource = rows;
            EmptyText.Visibility = ResortService.Index.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static ResortRow MakeRow(ResortEntry r, double? lat, double? lon)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(r.Country)) parts.Add(r.Country);
            if (lat.HasValue) parts.Add((r.DistanceMetersTo(lat.Value, lon.Value) / 1000.0).ToString("0", Cs) + " km");
            string status = null;
            if (r.Downloaded)
            {
                status = r.DownloadedTrails
                    ? string.Format(Cs, "staženo · {0} lanovek, {1} sjezdovek", r.LiftCount, r.RunCount)
                    : string.Format(Cs, "staženo · {0} lanovek (bez sjezdovek)", r.LiftCount);
                if (r.UpdateAvailable) status += " · je novější mapa";
            }
            return new ResortRow { Entry = r, Subtitle = string.Join(" · ", parts), StatusText = status };
        }

        private System.Windows.Threading.DispatcherTimer _searchTimer;
        private string _searchedOnServer = string.Empty;
        private HashSet<string> _serverIds = new HashSet<string>();

        private void Search_Changed(object sender, TextChangedEventArgs e)
        {
            Rebuild();
            // after a short pause in typing the service is asked too: the resort may be far away and not in the list of the area
            if (_searchTimer == null)
            {
                _searchTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };
                _searchTimer.Tick += async (s, args) =>
                {
                    _searchTimer.Stop();
                    await SearchServerAsync();
                };
            }
            _searchTimer.Stop();
            if (SearchBox.Text.Trim().Length >= 2) _searchTimer.Start();
        }

        private async System.Threading.Tasks.Task SearchServerAsync()
        {
            var query = SearchBox.Text.Trim();
            if (query.Length < 2 || query == _searchedOnServer) return;
            _searchedOnServer = query;
            ShowStatus("Hledám „" + query + "“ na serveru…");
            try
            {
                var found = await ResortService.SearchAsync(query);
                if (SearchBox.Text.Trim() != query) return;   // the text changed meanwhile
                _serverIds = new HashSet<string>(found.Select(f => f.Id));
                Rebuild();
                ShowStatus(found.Count == 0 ? "Na serveru nic nenalezeno." : "Nalezeno na serveru: " + found.Count + ".");
            }
            catch (Exception)
            {
                _searchedOnServer = string.Empty;
                ShowStatus("Hledání na serveru se nepodařilo (internet?). Zobrazují se jen známá střediska.");
            }
        }

        private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var row = List.SelectedItem as ResortRow;
            if (row == null) return;
            List.SelectedItem = null;
            NavigationService.Navigate(new Uri("/ResortPage.xaml?id=" + Uri.EscapeDataString(row.Entry.Id), UriKind.Relative));
        }

        // ---- finding resorts around you ----

        private async System.Threading.Tasks.Task<bool> LocateAsync(bool report)
        {
            try
            {
                var geolocator = new Geolocator { DesiredAccuracy = PositionAccuracy.Default };
                var position = await geolocator.GetGeopositionAsync(TimeSpan.FromMinutes(10), TimeSpan.FromSeconds(12)).AsTask();
                _lat = position.Coordinate.Point.Position.Latitude;
                _lon = position.Coordinate.Point.Position.Longitude;
                Rebuild();
                return true;
            }
            catch (Exception)
            {
                if (report) ShowStatus("Polohu se nepodařilo zjistit. Zapni polohu v nastavení telefonu.");
                return false;
            }
        }

        private async void Nearby_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            NearbyButton.IsEnabled = false;
            ShowStatus("Hledám střediska v okolí…");
            try
            {
                if (!_lat.HasValue && !await LocateAsync(true)) return;
                var count = await ResortService.RefreshNearbyAsync(_lat.Value, _lon.Value);
                var here = ResortService.FindContaining(_lat.Value, _lon.Value);
                ShowStatus(here != null
                    ? "Jsi v areálu: " + here.Name + ". Střediska ve výběru: " + count + "."
                    : "Střediska ve výběru: " + count + ". V areálu žádného nejsi.");
            }
            catch (Exception ex)
            {
                ShowStatus("Střediska se nepodařilo načíst (internet?): " + ex.Message);
            }
            finally
            {
                _busy = false;
                NearbyButton.IsEnabled = true;
            }
        }

        private void ShowStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}
