using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Threading;
using GpxSkiTracker.Controls;
using MapyCzWpClientRT.Core;
using MapyCzWpClientRT.Terrain3D;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Info;
using Windows.Devices.Geolocation;
using Windows.Devices.Sensors;

namespace GpxSkiTracker
{
    /// <summary>
    /// F0/F1 spike and control gallery (docs\ui\UI-PLAN.md): the new controls over the 3D map on the phone.
    /// Throw-away page, replaced by the real Záznam page in F3.
    /// </summary>
    public partial class MapSpikePage : PhoneApplicationPage
    {
        private static readonly double[] ButtonSizes = { 74, 100, 110 };
        private const double PanelSmall = 370;
        private const double PanelLarge = 620;

        private readonly DispatcherTimer _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly DateTime _opened = DateTime.UtcNow;
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private readonly CultureInfo _cs = new CultureInfo("cs-CZ");
        private Geolocator _geolocator;
        private Compass _compass;
        private bool _statusExpanded;
        private bool _panelLarge;
        private int _sizeIndex = 0;   // 74 DIP map buttons, confirmed on the phone
        private double _lastHeading = double.NaN;
        private bool _centered;
        private Point _headerDown;
        private string _lastEvent = "";
        private string _lastFix = "bez fixu";

        public MapSpikePage()
        {
            InitializeComponent();
            for (var i = 1; i <= 25; i++)
            {
                DetailList.Children.Add(new TextBlock
                {
                    Text = "řádek " + i + "  ·  posuvný obsah velkého panelu",
                    Style = (Style)Application.Current.Resources["GstBodyText"],
                    Margin = new Thickness(0, 6, 0, 6)
                });
            }
            _statusTimer.Tick += StatusTimer_Tick;
            Panel.SizeChanged += (s, e) => UpdateFollowAnchor();
            LayoutRoot.SizeChanged += (s, e) => UpdateFollowAnchor();
            PauseButton.HoldCompleted += (s, e) => SetState(RecState.Paused);
            PauseButton.HoldCancelled += (s, e) => _lastEvent = "pauza: podrž tlačítko déle";
            StopButton.HoldCompleted += (s, e) => _popover.Show(LayoutRoot, StopButton, "Opravdu ukončit záznam?", "ukončit",
                () => { SetState(RecState.Stopped); _lastEvent = "ukončeno, v aplikaci následuje stránka Dokončení"; },
                "pokračovat v pauze", () => _lastEvent = "ukončení zrušeno");
            StopButton.HoldCancelled += (s, e) => _lastEvent = "ukončení: podrž tlačítko déle";
            Mode.ModeChanged += (s, e) => _lastEvent = "režim: " + (Mode.Mode == RecordingMode.Ski ? "lyžování" : "gps logger");
            ApplyButtonSize();
            GpsBars.ShowNoPosition();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            try { Map.MapStyle = "winter"; } catch (Exception ex) { _lastEvent = "MapStyle: " + ex.Message; }
            Map.CenterOn(48.9517, 19.5997, 14);   // Jasná
            StartLocation();
            StartCompass();
            _statusTimer.Start();
            StatusTimer_Tick(null, null);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _statusTimer.Stop();
            StopLocation();
            StopCompass();
            Map.ClearPosition();
            _popover.Close();
            base.OnNavigatedFrom(e);
        }

        protected override void OnBackKeyPress(System.ComponentModel.CancelEventArgs e)
        {
            if (_popover.IsOpen)
            {
                _popover.Close();   // Back closes the popover first
                e.Cancel = true;
                return;
            }
            base.OnBackKeyPress(e);
        }

        // ---- the map never reads GPS or compass itself: the host feeds UpdatePosition and UpdateHeading ----

        private void StartLocation()
        {
            try
            {
                _geolocator = new Geolocator
                {
                    DesiredAccuracy = PositionAccuracy.High,
                    MovementThreshold = 0,
                    ReportInterval = 1000
                };
                _geolocator.PositionChanged += Geolocator_PositionChanged;
            }
            catch (Exception ex)
            {
                _lastEvent = "Geolocator: " + ex.GetType().Name + " " + ex.Message;
            }
        }

        private void StopLocation()
        {
            if (_geolocator != null)
            {
                _geolocator.PositionChanged -= Geolocator_PositionChanged;
                _geolocator = null;
            }
        }

        private void StartCompass()
        {
            try
            {
                _compass = Compass.GetDefault();
                if (_compass == null) { _lastEvent = "kompas: telefon ho nemá"; return; }
                _compass.ReportInterval = Math.Max(_compass.MinimumReportInterval, 100);
                _compass.ReadingChanged += Compass_ReadingChanged;
            }
            catch (Exception ex)
            {
                _compass = null;
                _lastEvent = "kompas: " + ex.GetType().Name + " " + ex.Message;
            }
        }

        private void StopCompass()
        {
            if (_compass != null)
            {
                _compass.ReadingChanged -= Compass_ReadingChanged;
                _compass.ReportInterval = 0;
                _compass = null;
            }
        }

        private void Compass_ReadingChanged(Compass sender, CompassReadingChangedEventArgs args)
        {
            var r = args.Reading;
            var heading = r.HeadingTrueNorth ?? r.HeadingMagneticNorth;
            CompassQuality quality;
            switch (r.HeadingAccuracy)
            {
                case MagnetometerAccuracy.High: quality = CompassQuality.High; break;
                case MagnetometerAccuracy.Approximate: quality = CompassQuality.Approximate; break;
                case MagnetometerAccuracy.Unreliable: quality = CompassQuality.Unreliable; break;
                default: quality = CompassQuality.Unknown; break;
            }
            _lastHeading = heading;
            Dispatcher.BeginInvoke(() => Map.UpdateHeading(heading, quality));
        }

        private void Geolocator_PositionChanged(Geolocator sender, PositionChangedEventArgs args)
        {
            var c = args.Position.Coordinate;
            var lat = c.Point.Position.Latitude;
            var lon = c.Point.Position.Longitude;
            Map.UpdatePosition(lat, lon, c.Accuracy, c.Speed ?? -1, c.Heading ?? -1, c.Timestamp);

            var speedKmh = (c.Speed ?? 0) * 3.6;
            var alt = c.Point.Position.Altitude;
            var accuracy = c.Accuracy;
            Dispatcher.BeginInvoke(() =>
            {
                _lastFix = string.Format(_cs, "fix ±{0:0} m", accuracy);
                GpsBars.Update(accuracy);
                SpeedTile.Value = speedKmh.ToString("0.0", _cs);
                AltTile.Value = double.IsNaN(alt) ? "–" : alt.ToString("0", _cs);
                if (!_centered)
                {
                    _centered = true;
                    UpdateFollowAnchor();
                    Map.CenterOn(lat, lon, 16);
                    Map.FollowPosition = true;
                }
            });
        }

        // ---- status line, memory, time ----

        private void StatusTimer_Tick(object sender, EventArgs e)
        {
            var cur = DeviceStatus.ApplicationCurrentMemoryUsage / 1048576.0;
            var peak = DeviceStatus.ApplicationPeakMemoryUsage / 1048576.0;
            MemTile.Value = cur.ToString("0", _cs);
            TimeTile.Value = (DateTime.UtcNow - _opened).ToString(@"h\:mm\:ss");

            var line = string.Format(_cs, "mapa {0} · {1} · kompas {2} · paměť {3:0}/{4:0} MB (limit {5:0})",
                Map.IsReady ? "hotová" : "načítá se", _lastFix,
                double.IsNaN(_lastHeading) ? "–" : _lastHeading.ToString("0", _cs) + "°",
                cur, peak, DeviceStatus.ApplicationMemoryUsageLimit / 1048576.0);
            if (!string.IsNullOrEmpty(_lastEvent)) line += "\n" + _lastEvent;
            if (_statusExpanded) line += "\n" + Map.Diagnostics;
            StatusText.Text = line;
        }

        private void Status_Up(object sender, MouseButtonEventArgs e)
        {
            _statusExpanded = !_statusExpanded;
            StatusTimer_Tick(null, null);
        }

        // ---- map buttons and sizes ----

        private void Toggle3D_Click(object sender, RoutedEventArgs e)
        {
            Map.Is3D = !Map.Is3D;
            _lastEvent = "3D " + (Map.Is3D ? "zapnuto" : "vypnuto");
        }

        /// <summary>The map keeps the followed position at this fraction of its height (default 2/3). The panel covers the bottom,
        /// so the position goes to the middle of the part that is still visible above the panel.</summary>
        private void UpdateFollowAnchor()
        {
            var h = LayoutRoot.ActualHeight;
            if (h < 100) return;
            var visible = h - Panel.ActualHeight;
            var fraction = visible / 2 / h;
            Map.FollowAnchorFraction = Math.Max(0.1, Math.Min(0.9, fraction));
        }

        private void Follow_Click(object sender, RoutedEventArgs e)
        {
            UpdateFollowAnchor();
            Map.FollowPosition = true;
            _lastEvent = "sledování zapnuto";
        }

        private void Size_Click(object sender, RoutedEventArgs e)
        {
            _sizeIndex = (_sizeIndex + 1) % ButtonSizes.Length;
            ApplyButtonSize();
        }

        private void ApplyButtonSize()
        {
            var s = ButtonSizes[_sizeIndex];
            Btn3D.Width = Btn3D.Height = s;
            BtnFollow.Width = BtnFollow.Height = s;
            SizeButton.Content = "velikost " + s.ToString("0");
        }

        // ---- two-height panel: tap or drag the header ----

        private void PanelHeader_Down(object sender, MouseButtonEventArgs e)
        {
            _headerDown = e.GetPosition(LayoutRoot);
            PanelHeader.CaptureMouse();
        }

        private void PanelHeader_Up(object sender, MouseButtonEventArgs e)
        {
            PanelHeader.ReleaseMouseCapture();
            var dy = e.GetPosition(LayoutRoot).Y - _headerDown.Y;
            if (Math.Abs(dy) < 30) SetPanel(!_panelLarge);   // tap toggles
            else SetPanel(dy < 0);                            // drag up = large, down = small
        }

        private void SetPanel(bool large)
        {
            _panelLarge = large;
            PanelChevron.Text = large ? "▼" : "▲";
            DetailScroll.Visibility = large ? Visibility.Visible : Visibility.Collapsed;
            var anim = new System.Windows.Media.Animation.DoubleAnimation
            {
                To = large ? PanelLarge : PanelSmall,
                Duration = TimeSpan.FromMilliseconds(200)
            };
            System.Windows.Media.Animation.Storyboard.SetTarget(anim, Panel);
            System.Windows.Media.Animation.Storyboard.SetTargetProperty(anim, new PropertyPath("Height"));
            var sb = new System.Windows.Media.Animation.Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
        }

        // ---- recording states: stopped -> (tap) recording -> (hold) paused -> (tap) recording / (hold) stopped ----

        private enum RecState { Stopped, Recording, Paused }

        private void SetState(RecState state)
        {
            StartButton.Visibility = state == RecState.Stopped ? Visibility.Visible : Visibility.Collapsed;
            Mode.Visibility = state == RecState.Stopped ? Visibility.Visible : Visibility.Collapsed;
            PauseButton.Visibility = state == RecState.Recording ? Visibility.Visible : Visibility.Collapsed;
            PausedRow.Visibility = state == RecState.Paused ? Visibility.Visible : Visibility.Collapsed;
            StateText.Text = state == RecState.Stopped ? "zastaveno"
                : state == RecState.Recording ? "nahrává" : "pozastaveno";
        }

        private void Start_Click(object sender, RoutedEventArgs e) { SetState(RecState.Recording); _lastEvent = "start"; }
        private void Resume_Click(object sender, RoutedEventArgs e) { SetState(RecState.Recording); _lastEvent = "pokračuje"; }

        // ---- popover demo (kept for deleting items etc.) ----

        private void Popover_Click(object sender, RoutedEventArgs e)
        {
            _popover.Show(LayoutRoot, Panel, "Záznam bude smazán.", "smazat",
                () => _lastEvent = "smazat (zkouška)",
                "zrušit", () => _lastEvent = "zrušeno");
        }

        // ---- test track ----

        private void Track_Click(object sender, RoutedEventArgs e)
        {
            double lat, lon;
            Map.GetCenter(out lat, out lon);
            const int n = 40;
            var la = new double[n];
            var lo = new double[n];
            for (var i = 0; i < n; i++)
            {
                var a = i * 2 * Math.PI / (n - 1);
                la[i] = lat + 0.004 * Math.Sin(a);
                lo[i] = lon + 0.006 * Math.Cos(a);
            }
            var line = new MapLine
            {
                Lat = la, Lon = lo, Width = 5,
                R = 0.9f, G = 0.25f, B = 0.2f, A = 1f,
                CasingWidth = 8, CasingR = 0, CasingG = 0, CasingB = 0, CasingA = 0.6f
            };
            Map.PostToRenderThread(() => Map.Overlays.SetLines("spike", new List<MapLine> { line }));
            _lastEvent = "zkušební trasa nastavena";
        }
    }
}
