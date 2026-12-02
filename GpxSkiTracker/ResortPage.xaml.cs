using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Shapes;
using GpxSkiTracker.Controls;
using GpxSkiTracker.Resorts;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    /// <summary>
    /// Středisko (F7): lifts and runs on the 3D map and the state of the resort in a two-height panel: open lifts and runs (live status where the
    /// service has it), snow reported by the community, snow forecast, the average day of other users. Data are cached; the state refreshes after two hours.
    /// </summary>
    public partial class ResortPage : PhoneApplicationPage
    {
        private const double PanelLargeHeight = 660;
        private static readonly TimeSpan InfoMaxAge = TimeSpan.FromHours(2);
        private static readonly string[] PeriodKeys = { "48hrs", "7days", "14days", "30days" };
        private static readonly string[] PeriodTexts = { "48 hodin", "7 dní", "14 dní", "30 dní" };
        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");

        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private ResortEntry _entry;
        private ResortGeometry _geometry;
        private ResortInfo _info;
        private ResortLive _live;
        private DateTime _infoFetchedUtc;
        private bool _busy, _fitted, _panelLarge, _statusLayer, _infoLoading;
        private Point _headerDown;

        public ResortPage()
        {
            InitializeComponent();
            PeriodChoice.SelectedIndex = 0;
        }

        // ---- lifecycle ----

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            string id;
            if (!NavigationContext.QueryString.TryGetValue("id", out id)) { NavigationService.GoBack(); return; }
            _entry = ResortService.Find(id);
            if (_entry == null) { NavigationService.GoBack(); return; }
            try { Map.MapStyle = AppSettings.MapStyle; } catch { }
            UpdateIcon3D();
            NameText.Text = _entry.Name;
            CountryText.Text = _entry.Country ?? string.Empty;
            ShowGeometry();
            if (!_fitted && (_entry.Latitude != 0 || _entry.Longitude != 0)) FitToBounds();
            var ignored = LoadInfoAsync(false);
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen) { _popover.Close(); e.Cancel = true; return; }
            if (_panelLarge) { SetPanelLarge(false); e.Cancel = true; return; }
            base.OnBackKeyPress(e);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _popover.Close();
            base.OnNavigatedFrom(e);
        }

        // ---- the map layer and the downloaded data ----

        private void ShowGeometry()
        {
            var downloaded = _entry.Downloaded;
            DeleteButton.Visibility = downloaded ? Visibility.Visible : Visibility.Collapsed;
            UpdateButton.Visibility = downloaded && !_entry.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
            DownloadButton.Content = !downloaded ? "stáhnout středisko" : "aktualizovat mapu";
            DownloadButton.Visibility = !downloaded || _entry.UpdateAvailable ? Visibility.Visible : Visibility.Collapsed;
            LiftsTile.Value = downloaded ? _entry.LiftCount.ToString(Cs) : "–";
            RunsTile.Value = downloaded && _entry.DownloadedTrails ? _entry.RunCount.ToString(Cs) : "–";
            AltTile.Value = "–";
            _geometry = null;

            if (!downloaded)
            {
                ResortLayer.Clear(Map);
                Legend.Visibility = Visibility.Collapsed;
                SetStatus(_entry.HasTrails ? "Po stažení budou lanovky a sjezdovky na mapě a použijí se při rozboru jízd; stažené středisko funguje offline."
                                           : "Pro toto středisko jsou k dispozici jen lanovky (bez sjezdovek).");
            }
            else
            {
                _geometry = ResortService.LoadGeometry(_entry);
                if (_geometry == null)
                {
                    SetStatus("Data střediska se nepodařilo načíst, stáhni je znovu.");
                }
                else
                {
                    DrawLayer();
                    Legend.Visibility = _geometry.Runs.Count > 0 && !_statusLayer ? Visibility.Visible : Visibility.Collapsed;
                    if (_geometry.SummitAltitude > _geometry.BaseAltitude) AltTile.Value = (_geometry.SummitAltitude - _geometry.BaseAltitude).ToString("0", Cs);
                    SetStatus(_entry.UpdateAvailable ? "Na serveru je novější mapa."
                        : string.Empty);
                }
            }
            SetPanelHeight();
        }

        private void DrawLayer()
        {
            if (_geometry == null) return;
            ResortLayer.Draw(Map, _geometry, _statusLayer ? _live : null);
        }

        private void SetStatus(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
        }

        private void FitToBounds()
        {
            _fitted = true;
            if (_entry.Bounds.Count < 3) { Map.CenterOn(_entry.Latitude, _entry.Longitude, 14); return; }
            var minLat = _entry.Bounds.Min(p => p[0]); var maxLat = _entry.Bounds.Max(p => p[0]);
            var minLon = _entry.Bounds.Min(p => p[1]); var maxLon = _entry.Bounds.Max(p => p[1]);
            var cLat = (minLat + maxLat) / 2; var cLon = (minLon + maxLon) / 2;
            var latSpan = Math.Max(maxLat - minLat, 0.002);
            var lonSpan = Math.Max(maxLon - minLon, 0.002);
            var cos = Math.Max(0.2, Math.Cos(cLat * Math.PI / 180));
            var w = LayoutRoot.ActualWidth > 100 ? LayoutRoot.ActualWidth : 480;
            var h = LayoutRoot.ActualHeight > 100 ? LayoutRoot.ActualHeight : 800;
            const double panel = 300;
            var zx = Math.Log(w * 0.85 * 360 / (256 * lonSpan), 2);
            var zy = Math.Log((h - panel) * 0.8 * 360 * cos / (256 * latSpan), 2);
            var zoom = (int)Math.Max(9, Math.Min(16, Math.Floor(Math.Min(zx, zy))));
            var degPerPx = 360 * cos / (256 * Math.Pow(2, zoom));
            Map.CenterOn(cLat - panel / 2 * degPerPx, cLon, zoom);
        }

        private async void Download_Click(object sender, RoutedEventArgs e)
        {
            if (_busy) return;
            _busy = true;
            DownloadButton.IsEnabled = UpdateButton.IsEnabled = false;
            SetStatus("Stahuji…");
            try
            {
                await ResortService.DownloadAsync(_entry);
                ShowGeometry();
                await LoadLiveAsync();
            }
            catch (Exception ex)
            {
                SetStatus("Stažení se nepodařilo (internet?): " + ex.Message);
            }
            finally
            {
                _busy = false;
                DownloadButton.IsEnabled = UpdateButton.IsEnabled = true;
            }
        }

        private void Delete_Click(object sender, RoutedEventArgs e)
        {
            _popover.Show(LayoutRoot, Panel, "Smazat stažená data střediska? Půjdou kdykoli stáhnout znovu.", "smazat",
                () => { ResortService.Delete(_entry); _live = null; _statusLayer = false; BtnStatus.Visibility = Visibility.Collapsed; ShowGeometry(); ShowInfo(); },
                "ponechat", null);
        }

        // ---- state of the resort ----

        private async System.Threading.Tasks.Task LoadInfoAsync(bool force)
        {
            if (_infoLoading) return;
            _infoLoading = true;
            try
            {
                DateTime fetched;
                var cached = ResortService.CachedInfo(_entry, out fetched);
                if (cached != null) { _info = cached; _infoFetchedUtc = fetched; ShowInfo(); }
                if (force || cached == null || (DateTime.UtcNow - fetched) > InfoMaxAge)
                {
                    InfoStatus.Text = "Načítám stav…";
                    try
                    {
                        _info = await ResortService.RefreshInfoAsync(_entry);
                        _infoFetchedUtc = DateTime.UtcNow;
                        ShowInfo();
                    }
                    catch (Exception ex)
                    {
                        InfoStatus.Text = (cached != null ? "Stav se nepodařilo obnovit (internet?), zobrazuji uložený. " : "Stav se nepodařilo načíst (internet?). ") + ex.Message;
                    }
                }
                await LoadLiveAsync();
            }
            finally
            {
                _infoLoading = false;
            }
        }

        private async System.Threading.Tasks.Task LoadLiveAsync()
        {
            if (_info == null || !_info.SupportsLiveStatus) { _live = null; ShowLive(); return; }
            try { _live = await ResortService.FetchLiveAsync(_entry); }
            catch { _live = null; }
            ShowLive();
        }

        private static string Stamp(DateTime utc)
        {
            return utc.ToLocalTime().ToString("d. M. H:mm", Cs);
        }

        private void ShowInfo()
        {
            if (_info == null) return;
            InfoStatus.Text = "Stav načten " + Stamp(_infoFetchedUtc) + ".";
            StatusPageButton.Visibility = string.IsNullOrEmpty(_info.StatusPage) ? Visibility.Collapsed : Visibility.Visible;
            ShowOperation();
            ShowSnow();
            ShowForecast();
            ShowAverages();
        }

        // ---- operation: open lifts and runs ----

        private void ShowOperation()
        {
            var i = _info;
            if (i.SupportsStatus && i.LiftsTotal.HasValue && i.RunsTotal.HasValue)
            {
                OpsGrid.Visibility = Visibility.Visible;
                OpsLifts.Value = i.LiftsOpen + " / " + i.LiftsTotal;
                OpsRuns.Value = i.RunsOpen + " / " + i.RunsTotal;
                OpsPercent.Value = i.RunsTotal > 0 ? (100.0 * (i.RunsOpen ?? 0) / i.RunsTotal.Value).ToString("0", Cs) : "–";
                var note = i.StatusAsOfUtc.HasValue ? "Stav k " + Stamp(i.StatusAsOfUtc.Value) + ". " : string.Empty;
                OpsNote.Text = note + "Podle oficiálních stránek střediska, s opravami od uživatelů Slopes.";
                if (i.LastChangeText != null) OpsNote.Text += " " + i.LastChangeText + ".";
                OpsBreakdown.Text = i.RunBreakdown.Count == 0 ? string.Empty
                    : "Otevřené sjezdovky podle obtížnosti: " + string.Join(", ", i.RunBreakdown.Select(b => DifficultyText(b.Key) + " " + (b.Value * 100).ToString("0", Cs) + " %"));
            }
            else
            {
                OpsGrid.Visibility = Visibility.Collapsed;
                OpsNote.Text = "Pro toto středisko služba nemá stav provozu (počty otevřených lanovek a sjezdovek)."
                    + (string.IsNullOrEmpty(i.StatusPage) ? string.Empty : " Aktuální stav bývá na stránkách střediska.");
                OpsBreakdown.Text = string.Empty;
            }
        }

        private static string DifficultyText(string key)
        {
            switch (key)
            {
                case "very_easy": return "velmi lehké";
                case "easy": return "lehké";
                case "intermediate": case "intermediate_easy": case "intermediate_advanced": return "střední";
                case "advanced": case "advanced_intermediate": case "expert": case "expert_high_exposure": return "těžké";
                default: return key;
            }
        }

        private void ShowLive()
        {
            LiftsPanel.Children.Clear();
            var usable = _live != null && _geometry != null && _live.Generation == _entry.DownloadedGeneration;
            BtnStatus.Visibility = usable ? Visibility.Visible : Visibility.Collapsed;
            if (_live != null && _geometry == null)
            {
                OpsBreakdown.Text += (OpsBreakdown.Text.Length > 0 ? " " : string.Empty) + "Pro stav jednotlivých lanovek stáhni středisko.";
            }
            if (_live != null && _geometry != null && !usable)
            {
                OpsBreakdown.Text += (OpsBreakdown.Text.Length > 0 ? " " : string.Empty) + "Mapa je jiné verze než stav, aktualizuj středisko.";
            }
            if (!usable) { _statusLayer = false; return; }

            if (_info != null && !(_info.SupportsStatus && _info.LiftsTotal.HasValue))
            {
                // the summary is missing: count from the live status
                OpsGrid.Visibility = Visibility.Visible;
                var lifts = _geometry.Lifts.Where(l => l.Index >= 0 && l.Index < _live.Lifts.Length).Select(l => _live.Lifts[l.Index]).ToList();
                var runs = _geometry.Runs.Where(r => r.Index >= 0 && r.Index < _live.Runs.Length).Select(r => _live.Runs[r.Index]).ToList();
                var runsOpen = runs.Count(d => ResortLive.KindOf(d) == ResortLive.Kind.Open);
                OpsLifts.Value = lifts.Count(d => ResortLive.KindOf(d) == ResortLive.Kind.Open) + " / " + lifts.Count;
                OpsRuns.Value = runsOpen + " / " + runs.Count;
                OpsPercent.Value = runs.Count > 0 ? (100.0 * runsOpen / runs.Count).ToString("0", Cs) : "–";
                OpsNote.Text = _live.AsOfUtc.HasValue ? "Stav k " + Stamp(_live.AsOfUtc.Value) + "." : string.Empty;
            }

            var title = new TextBlock { Text = "lanovky podle stavu", Style = (Style)Application.Current.Resources["GstLabelText"], Margin = new Thickness(0, 4, 0, 4) };
            LiftsPanel.Children.Add(title);
            foreach (var lift in _geometry.Lifts.OrderBy(l => ResortLive.KindOf(Digit(_live.Lifts, l.Index))).ThenBy(l => l.Name))
            {
                var digit = Digit(_live.Lifts, lift.Index);
                var kind = ResortLive.KindOf(digit);
                var dot = new Ellipse { Width = 14, Height = 14, Margin = new Thickness(0, 0, 10, 0), Fill = new SolidColorBrush(KindColor(kind)), VerticalAlignment = VerticalAlignment.Center };
                var name = new TextBlock { Text = lift.Name, FontSize = 17, Foreground = (Brush)Application.Current.Resources["GstTextBrush"], TextWrapping = TextWrapping.Wrap };
                var state = new TextBlock
                {
                    Text = ResortLive.TextOf(digit) + (ResortLive.IsCorrected(digit) ? " (opraveno daty uživatelů)" : string.Empty),
                    FontSize = 14, Foreground = (Brush)Application.Current.Resources["GstSubtleBrush"], TextWrapping = TextWrapping.Wrap
                };
                var texts = new StackPanel { Margin = new Thickness(0, 3, 0, 5) };
                texts.Children.Add(name);
                texts.Children.Add(state);
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(texts, 1);
                row.Children.Add(dot);
                row.Children.Add(texts);
                LiftsPanel.Children.Add(row);
            }
        }

        private static int Digit(int[] digits, int index)
        {
            return index >= 0 && index < digits.Length ? digits[index] : 9;
        }

        private static Color KindColor(ResortLive.Kind kind)
        {
            switch (kind)
            {
                case ResortLive.Kind.Open: return Color.FromArgb(255, 0x34, 0xC7, 0x59);
                case ResortLive.Kind.Hold: return Color.FromArgb(255, 0xFF, 0x9F, 0x0A);
                case ResortLive.Kind.Scheduled: return Color.FromArgb(255, 0xFF, 0xCC, 0x00);
                case ResortLive.Kind.Closed: return Color.FromArgb(255, 0xFF, 0x45, 0x3A);
                default: return Color.FromArgb(255, 0x99, 0x99, 0x99);
            }
        }

        private void ToggleStatus_Click(object sender, RoutedEventArgs e)
        {
            _statusLayer = !_statusLayer;
            BtnStatus.Background = (Brush)Application.Current.Resources[_statusLayer ? "PhoneAccentBrush" : "GstButtonBrush"];
            DrawLayer();
            Legend.Visibility = _geometry != null && _geometry.Runs.Count > 0 && !_statusLayer ? Visibility.Visible : Visibility.Collapsed;
        }

        private async void StatusPage_Click(object sender, RoutedEventArgs e)
        {
            Uri uri;
            if (_info != null && Uri.TryCreate(_info.StatusPage, UriKind.Absolute, out uri))
            {
                try { await Windows.System.Launcher.LaunchUriAsync(uri); } catch { }
            }
        }

        // ---- snow reported by the community ----

        private static readonly string[] SnowOrder = { "dumping", "fresh_powder", "packed", "groomed", "granular", "wet", "icy", "thin" };

        private static string SnowName(string key)
        {
            switch (key)
            {
                case "dumping": return "vydatně sněží";
                case "fresh_powder": return "čerstvý prašan";
                case "packed": return "udusaný";
                case "groomed": return "upravený";
                case "granular": return "zrnitý";
                case "wet": return "mokrý, těžký";
                case "icy": return "namrzlý";
                case "thin": return "tenká vrstva";
                default: return key;
            }
        }

        private static Color SnowColor(string key)
        {
            switch (key)
            {
                case "dumping": return Color.FromArgb(255, 0x3C, 0x51, 0x9D);
                case "fresh_powder": return Color.FromArgb(255, 0x52, 0x75, 0xB5);
                case "packed": return Color.FromArgb(255, 0x8D, 0xA4, 0xD4);
                case "groomed": return Color.FromArgb(255, 0x56, 0xB0, 0x62);
                case "granular": return Color.FromArgb(255, 0x86, 0xB1, 0x94);
                case "wet": return Color.FromArgb(255, 0x92, 0x93, 0x92);
                case "icy": return Color.FromArgb(255, 0xE0, 0x9D, 0x62);
                default: return Color.FromArgb(255, 0xEA, 0xD2, 0x63);
            }
        }

        private void ShowSnow()
        {
            var i = _info;
            SnowText.Text = string.IsNullOrWhiteSpace(i.SnowDescription) ? "Zatím žádná hlášení." : i.SnowDescription;
            SnowAsOf.Text = (i.SnowAsOfUtc.HasValue ? "stav k " + Stamp(i.SnowAsOfUtc.Value) + " · " : string.Empty)
                + "popis je ze služby anglicky; hlasují uživatelé po jízdě (až 4 kategorie)";
            ShowVotes();
        }

        private void Period_Changed(object sender, EventArgs e)
        {
            ShowVotes();
        }

        private void ShowVotes()
        {
            BarsPanel.Children.Clear();
            VotesSummary.Text = string.Empty;
            if (_info == null) return;
            var index = Math.Max(0, PeriodChoice.SelectedIndex);
            Dictionary<string, double> votes;
            if (!_info.SnowVotes.TryGetValue(PeriodKeys[index], out votes))
            {
                VotesSummary.Text = "Za posledních " + PeriodTexts[index] + " není dost hlášení.";
                return;
            }

            const double maxBar = 190;
            foreach (var key in SnowOrder)
            {
                double share;
                if (!votes.TryGetValue(key, out share)) share = 0;
                var label = new TextBlock { Text = SnowName(key), FontSize = 15, Width = 130, Foreground = (Brush)Application.Current.Resources["GstTextBrush"], VerticalAlignment = VerticalAlignment.Center };
                var bar = new Rectangle { Height = 16, Width = Math.Max(2, Math.Min(1, share) * maxBar), Fill = new SolidColorBrush(SnowColor(key)), VerticalAlignment = VerticalAlignment.Center };
                var percent = new TextBlock { Text = (share * 100).ToString("0", Cs) + " %", FontSize = 14, Margin = new Thickness(8, 0, 0, 0), Foreground = (Brush)Application.Current.Resources["GstSubtleBrush"], VerticalAlignment = VerticalAlignment.Center };
                var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(label);
                row.Children.Add(bar);
                row.Children.Add(percent);
                BarsPanel.Children.Add(row);
            }

            var top = votes.OrderByDescending(v => v.Value).First();
            var name = SnowName(top.Key);
            VotesSummary.Text = top.Value >= 0.5 ? "Většinou: " + name + "."
                : top.Value >= 0.2 ? "Část lidí: " + name + "." : "Jen málo lidí: " + name + ".";
        }

        // ---- forecast ----

        private static string PrecipitationText(string type)
        {
            switch (type)
            {
                case "snow": return "sníh";
                case "rain": return "déšť";
                case "ice": return "led";
                case "mixed": return "smíšené";
                default: return string.Empty;
            }
        }

        private void ShowForecast()
        {
            ForecastPanel.Children.Clear();
            var i = _info;
            if (i.Forecast.Count == 0)
            {
                ForecastNote.Text = "Předpověď pro toto středisko není.";
                return;
            }

            const double full = 25.5;       // the bar is full at 25 cm
            const double maxBar = 150;
            foreach (var day in i.Forecast.Take(10))
            {
                var total = day.DayDepthCm + day.NightDepthCm;
                var dayText = day.Date.ToString("ddd d. M.", Cs);
                var amount = total < 1 ? "< 1 cm" : total.ToString("0", Cs) + " cm";
                var kinds = string.Join(" / ", new[] { PrecipitationText(day.DayType), PrecipitationText(day.NightType) }.Where(s => s.Length > 0).Distinct());
                var date = new TextBlock { Text = dayText, FontSize = 15, Width = 90, Foreground = (Brush)Application.Current.Resources["GstTextBrush"], VerticalAlignment = VerticalAlignment.Center };
                var bar = new Rectangle { Height = 14, Width = total < 1 ? 2 : Math.Max(4, Math.Min(1, total / full) * maxBar), VerticalAlignment = VerticalAlignment.Center,
                    Fill = new SolidColorBrush(total < 1 ? Color.FromArgb(255, 0x66, 0x66, 0x66) : SnowColor("fresh_powder")) };
                var text = new TextBlock { Text = amount + (kinds.Length > 0 && total >= 1 ? " · " + kinds : string.Empty), FontSize = 14, Margin = new Thickness(8, 0, 0, 0),
                    Foreground = (Brush)Application.Current.Resources["GstSubtleBrush"], VerticalAlignment = VerticalAlignment.Center };
                var row = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 2) };
                row.Children.Add(date);
                row.Children.Add(bar);
                row.Children.Add(text);
                ForecastPanel.Children.Add(row);
            }

            var sum = i.Forecast.Take(10).Sum(d => d.DayDepthCm + d.NightDepthCm);
            var source = i.ForecastSource == "opensnow" ? "OpenSnow" : i.ForecastSource == "accuweather" ? "AccuWeather" : (i.ForecastSource ?? "neznámý zdroj");
            ForecastNote.Text = "Zdroj: " + source + (i.ForecastAsOfUtc.HasValue ? ", stav k " + Stamp(i.ForecastAsOfUtc.Value) : string.Empty)
                + ". Součet na " + Math.Min(10, i.Forecast.Count) + " dní: " + sum.ToString("0", Cs) + " cm. Je to předpověď nového sněhu, ne napadlý sníh; teplota a vítr v datech nejsou.";
        }

        // ---- average day of the users ----

        private static string Duration(double? seconds)
        {
            if (!seconds.HasValue) return "–";
            var t = TimeSpan.FromSeconds(seconds.Value);
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00} h", (int)t.TotalHours, t.Minutes);
        }

        private void ShowAverages()
        {
            var i = _info;
            var any = i.AvgVerticalM.HasValue || i.AvgRuns.HasValue;
            AvgGrid.Visibility = any ? Visibility.Visible : Visibility.Collapsed;
            if (!any) { AvgNote.Text = "Pro středisko zatím nejsou data uživatelů."; return; }
            A1.Value = i.AvgVerticalM.HasValue ? i.AvgVerticalM.Value.ToString("N0", Cs) : "–";
            A2.Value = i.AvgDistanceM.HasValue ? (i.AvgDistanceM.Value / 1000.0).ToString("0.0", Cs) : "–";
            A3.Value = i.AvgRuns.HasValue ? i.AvgRuns.Value.ToString("0.0", Cs) : "–";
            A4.Value = Duration(i.AvgRunTimeS);
            A5.Value = Duration(i.AvgLiftTimeS);
            A6.Value = i.AvgSpeedMps.HasValue ? (i.AvgSpeedMps.Value * 3.6).ToString("0.0", Cs) : "–";
            AvgNote.Text = "Průměr uživatelů Slopes za jeden den na tomto středisku" + (i.AvgAsOfUtc.HasValue ? " (k " + i.AvgAsOfUtc.Value.ToLocalTime().ToString("d. M. yyyy", Cs) + ")" : string.Empty)
                + ". Není to počet lidí na svahu ani vytížení.";
        }

        private async void Refresh_Click(object sender, RoutedEventArgs e)
        {
            RefreshButton.IsEnabled = false;
            try { await LoadInfoAsync(true); }
            finally { RefreshButton.IsEnabled = true; }
        }

        // ---- two-height panel ----

        private void SetPanelHeight()
        {
            if (_panelLarge) return;
            var compact = _entry.Downloaded && !_entry.UpdateAvailable;
            AnimateHeight(compact ? 236 : 372);
        }

        private void PanelHeader_Down(object sender, MouseButtonEventArgs e)
        {
            _headerDown = e.GetPosition(LayoutRoot);
            PanelHeader.CaptureMouse();
        }

        private void PanelHeader_Up(object sender, MouseButtonEventArgs e)
        {
            PanelHeader.ReleaseMouseCapture();
            var dy = e.GetPosition(LayoutRoot).Y - _headerDown.Y;
            if (Math.Abs(dy) < 30) SetPanelLarge(!_panelLarge);
            else SetPanelLarge(dy < 0);
        }

        private void SetPanelLarge(bool large)
        {
            _panelLarge = large;
            PanelChevron.Text = large ? "▼" : "▲";
            DetailScroll.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
            if (large) AnimateHeight(PanelLargeHeight);
            else SetPanelHeight();
        }

        private void AnimateHeight(double to)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(200) };
            System.Windows.Media.Animation.Storyboard.SetTarget(anim, Panel);
            System.Windows.Media.Animation.Storyboard.SetTargetProperty(anim, new PropertyPath("Height"));
            var sb = new System.Windows.Media.Animation.Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
        }

        // ---- map buttons ----

        private void Toggle3D_Click(object sender, RoutedEventArgs e)
        {
            Map.Is3D = !Map.Is3D;
            UpdateIcon3D();
        }

        private void UpdateIcon3D()
        {
            var path = Map.Is3D ? "/Assets/Icons/3d_color.png" : "/Assets/Icons/3d_gray.png";
            Icon3D.Source = new System.Windows.Media.Imaging.BitmapImage(new Uri(path, UriKind.Relative));
        }
    }
}
