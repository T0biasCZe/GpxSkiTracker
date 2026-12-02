using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Threading;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Controls;
using GpxSkiTracker.ViewModels;
using MapyCzWpClientRT.Core;
using MapyCzWpClientRT.Terrain3D;
using Microsoft.Phone.Controls;
using Windows.Devices.Geolocation;
using Windows.Devices.Sensors;

namespace GpxSkiTracker
{
    /// <summary>
    /// Záznam (F3, docs\ui\UI-PLAN.md 3.1): the home page. Full-screen 3D map, GPS signal and map buttons over it and one panel with the
    /// numbers and the recording controls. The map never reads the sensors itself, so this page feeds it position and compass.
    /// </summary>
    public partial class RecordPage : PhoneApplicationPage
    {
        private const double PanelStoppedHeight = 282;
        private const double PanelRunningHeight = 208;
        private const double PanelLargeHeight = 540;
        private const int TrackMaxPoints = 1200;

        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");

        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        private readonly ConfirmPopover _popover = new ConfirmPopover();
        private Geolocator _geolocator;
        private Compass _compass;
        private bool _centered;
        private bool _panelLarge;
        private Point _headerDown;
        private double? _geoAltitude;
        private int _trackSampleCount = -1;
        private bool _trackDrawn;
        private DateTime _lastTrackDraw = DateTime.MinValue;
        private Action _bannerAction;
        private bool _locationOff;
        private string _layerResortId;
        private bool _resortChecking;
        private DateTime _lastResortCheck = DateTime.MinValue;
        private GpxSkiTracker.Slopes.FriendsLayer _friendsLayer;

        public RecordPage()
        {
            InitializeComponent();
            Panel.SizeChanged += (s, e) => UpdateFollowAnchor();
            LayoutRoot.SizeChanged += (s, e) => UpdateFollowAnchor();
            _timer.Tick += (s, e) => Tick();
            ModePicker.SetItems(RecordingModes.All.Select(m => new ImageComboBoxItem { Value = m, Text = RecordingModes.Title(m), ImageLocalPath = RecordingModes.IconPath(m) }), 0);
            ModePicker.SelectionChanged += Mode_Changed;
            NavBar.ItemClicked += NavBar_ItemClicked;
            Map.MapTapped += Map_MapTapped;
            PauseButton.HoldCompleted += (s, e) => Vm.PauseTracking();
            PauseButton.HoldCancelled += (s, e) => ShowBanner("Pauza: podrž tlačítko, až se zaplní.", null, null, 3);
            StopButton.HoldCompleted += StopButton_HoldCompleted;
            StopButton.HoldCancelled += (s, e) => ShowBanner("Ukončení: podrž tlačítko, až se zaplní.", null, null, 3);
            GpsBars.ShowNoPosition();
            Map.Loaded += (s, e) => _mapLoaded = true;
        }

        private bool _mapLoaded;
        private bool _reattaching;

        /// <summary>
        /// Takes the map out of the page and puts the same control back once it has unloaded: it creates a new connection to the graphics
        /// device and uploads what it keeps in memory again. Waiting for Unloaded matters: the control ignores a Loaded that comes while its
        /// old connection still exists.
        /// </summary>
        private void ReattachMap()
        {
            if (_reattaching) return;
            var index = LayoutRoot.Children.IndexOf(Map);
            if (index < 0) return;
            _reattaching = true;
            RoutedEventHandler unloaded = null;
            Action putBack = () =>
            {
                if (!_reattaching) return;
                _reattaching = false;
                Map.Unloaded -= unloaded;
                if (!LayoutRoot.Children.Contains(Map)) LayoutRoot.Children.Insert(Math.Min(index, LayoutRoot.Children.Count), Map);
            };
            unloaded = (s, e) => Dispatcher.BeginInvoke(putBack);
            Map.Unloaded += unloaded;
            LayoutRoot.Children.Remove(Map);

            // should Unloaded not come, the map is back in half a second anyway
            var guard = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            guard.Tick += (s, e) => { guard.Stop(); putBack(); };
            guard.Start();
        }

        private static MainViewModel Vm { get { return App.ViewModel; } }

        // ---- lifecycle ----

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            // back from outside the app (minimised, another app): the surface lost its graphics device and stayed black; put the same map back
            // into the page so it connects again (its terrain and tiles are still in memory: nothing is read from disk or the internet)
            if (!e.IsNavigationInitiator && e.NavigationMode != NavigationMode.New && _mapLoaded) ReattachMap();
            try { Map.MapStyle = AppSettings.MapStyle; } catch { }
            UpdateIcon3D();
            _layerResortId = null;
            _lastResortCheck = DateTime.MinValue;
            ModePicker.Select(Vm.CurrentMode);
            SpeedTile.Value = (0.0).ToString("0.0", Cs);   // until the first fix arrives
            ApplyModeLayout();
            SyncState();
            Vm.PropertyChanged += Vm_PropertyChanged;
            StartLocation();
            StartCompass();
            _timer.Start();
            _trackSampleCount = -1;
            Tick();
            var ignored = Vm.ImportDemoTracksOnceAsync();
            GpxSkiTracker.Slopes.SlopesSync.AutoSync();
            GpxSkiTracker.Slopes.SlopesSync.StateChanged += Sync_StateChanged;
            EnableMapyCzLink();
            StartFriends();

            if (Notice != null)
            {
                ShowBanner(Notice, null, null, 6);
                Notice = null;
            }
            else if (Vm.PendingFinish && Vm.TrackingStatus != TrackingSessionStatus.Stopped)
            {
                // the app was closed while the recording waited for save / discard
                ShowBanner("Záznam čeká na uložení.", "dokončit",
                    () => NavigationService.Navigate(new Uri("/FinishPage.xaml", UriKind.Relative)), 0);
            }

            double lat, lon;
            Map.GetCenter(out lat, out lon);
            if (!_centered && Vm.Samples.Count > 0)
            {
                var last = Vm.Samples[Vm.Samples.Count - 1];
                Map.CenterOn(last.Latitude, last.Longitude, 16);   // restored recording: start where it ended
            }
            else if (!_centered)
            {
                Map.CenterOn(48.9517, 19.5997, 14);                // Jasná until the first fix arrives
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            _timer.Stop();
            Vm.PropertyChanged -= Vm_PropertyChanged;
            StopLocation();
            StopCompass();
            Map.ClearPosition();
            StopFriends();
            GpxSkiTracker.Slopes.SlopesSync.StateChanged -= Sync_StateChanged;
            _popover.Close();
            // _centered stays true: when this page instance is reused (back from Deník or Nastavení), the return does not recentre the map.
            // (Windows Phone Silverlight has no NavigationCacheMode: setting it in XAML crashes the page on load.)
            base.OnNavigatedFrom(e);
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_popover.IsOpen)
            {
                _popover.Close();
                e.Cancel = true;
                return;
            }
            if (ModePicker.IsOpen)
            {
                ModePicker.Close();
                e.Cancel = true;
                return;
            }
            if (_panelLarge)
            {
                SetPanelLarge(false);
                e.Cancel = true;
                return;
            }
            base.OnBackKeyPress(e);
        }

        private void Vm_PropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == "TrackingStatus") Dispatcher.BeginInvoke((Action)SyncState);
        }

        // ---- state: stopped / recording / paused follow the view model ----

        private void SyncState()
        {
            var status = Vm.TrackingStatus;
            var stopped = status == TrackingSessionStatus.Stopped;
            StartButton.Visibility = stopped ? Visibility.Visible : Visibility.Collapsed;
            WarmupButton.Visibility = StartButton.Visibility;
            SyncWarmup();
            ModePicker.Visibility = stopped ? Visibility.Visible : Visibility.Collapsed;
            PauseButton.Visibility = status == TrackingSessionStatus.Running ? Visibility.Visible : Visibility.Collapsed;
            PausedRow.Visibility = status == TrackingSessionStatus.Paused ? Visibility.Visible : Visibility.Collapsed;
            var modeText = RecordingModes.Title(Vm.CurrentMode);
            StateText.Text = stopped ? "zastaveno"
                : status == TrackingSessionStatus.Running ? "nahrává · " + modeText : "pozastaveno · " + modeText;
            if (!_panelLarge) AnimatePanelHeight(stopped ? PanelStoppedHeight : PanelRunningHeight);
            if (stopped) { RemoveTrack(); }
        }

        private void Start_Click(object sender, RoutedEventArgs e)
        {
            Vm.SetMode(SelectedMode);
            Vm.StartTracking();
            SyncState();
        }

        private void Resume_Click(object sender, RoutedEventArgs e)
        {
            Vm.StartTracking();
            SyncState();
        }

        private void StopButton_HoldCompleted(object sender, EventArgs e)
        {
            // The hold is the protection against a slip; the Dokončení page decides between save and discard (nothing is deleted before that).
            NavigationService.Navigate(new Uri("/FinishPage.xaml", UriKind.Relative));
        }

        /// <summary>Message for the next visit of this page (set by the Dokončení page after save / discard).</summary>
        internal static string Notice;

        private RecordingMode SelectedMode
        {
            get { return ModePicker.SelectedValue is RecordingMode ? (RecordingMode)ModePicker.SelectedValue : RecordingMode.Ski; }
        }

        private void Mode_Changed(object sender, EventArgs e)
        {
            if (!Vm.SetMode(SelectedMode)) ModePicker.Select(Vm.CurrentMode);
            if (Vm.CurrentMode != RecordingMode.Ski) ClearResort();
            else _lastResortCheck = DateTime.MinValue;   // look for the resort again at the next fix
            ApplyModeLayout();
        }

        private void NavBar_ItemClicked(object sender, NavItemEventArgs e)
        {
            switch (e.Item)
            {
                case NavItem.Diary:
                    NavigationService.Navigate(new Uri("/DiaryPage.xaml", UriKind.Relative));
                    break;
                case NavItem.Resorts:
                    NavigationService.Navigate(new Uri("/ResortsPage.xaml", UriKind.Relative));
                    break;
                case NavItem.Settings:
                    NavigationService.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
                    break;
            }
        }

        // ---- the numbers of each mode ----

        private void ApplyModeLayout()
        {
            var ski = RecordingModes.UsesRunAnalysis(Vm.CurrentMode);
            Tile1.Label = "výška"; Tile1.Unit = "m";
            Tile3.Label = "čas"; Tile3.Unit = "";
            if (ski)
            {
                Tile2.Label = "jízdy"; Tile2.Unit = "";
                D1.Label = "vertikála"; D1.Unit = "m";
                D2.Label = "max. rychlost"; D2.Unit = "km/h";
                D3.Label = "na lyžích"; D3.Unit = "km";
                D4.Label = "průměrná rychlost"; D4.Unit = "km/h";
                D5.Label = "vzdálenost celkem"; D5.Unit = "km";
            }
            else
            {
                Tile2.Label = "vzdálenost"; Tile2.Unit = "km";
                D1.Label = "stoupání"; D1.Unit = "m";
                D2.Label = "klesání"; D2.Unit = "m";
                D3.Label = "max. rychlost"; D3.Unit = "km/h";
                D4.Label = "průměr za pohybu"; D4.Unit = "km/h";
                D5.Label = "nejnižší bod"; D5.Unit = "m";
                D6.Label = "nejvyšší bod"; D6.Unit = "m";
            }
            D5.Visibility = Visibility.Visible;
            D6.Visibility = ski ? Visibility.Collapsed : Visibility.Visible;
            SyncStateText();
            Tick();
        }

        private void SyncStateText()
        {
            // the mode word in the state line follows the mode
            var status = Vm.TrackingStatus;
            if (status == TrackingSessionStatus.Stopped) StateText.Text = "zastaveno";
        }

        private void Tick()
        {
            if (GpxSkiTracker.Slopes.SlopesAccount.LocationShare) { var poll = GpxSkiTracker.Slopes.SlopesBeacon.PollAsync(); }
            var st = Vm.LiveStats;
            st.Update(Vm.Samples, Vm.CurrentSessionStartIndex, DateTime.UtcNow);
            var ski = RecordingModes.UsesRunAnalysis(Vm.CurrentMode);
            var alt = st.CurrentAltitude ?? _geoAltitude;
            Tile1.Value = alt.HasValue ? alt.Value.ToString("0", Cs) : "–";
            Tile3.Value = FormatTime(st.ActiveTime);

            var avgKmh = st.AverageMovingSpeedMetersPerSecond * 3.6;
            var maxKmh = st.MaxSpeedMetersPerSecond * 3.6;
            if (ski)
            {
                var downhill = Vm.ArchivedTrackAnalysisSections == null
                    ? new List<SkiSection>()
                    : Vm.ArchivedTrackAnalysisSections.Where(x => x.Type == SkiSectionType.Downhill).ToList();
                Tile2.Value = downhill.Count.ToString(Cs);
                var vertical = downhill.Count > 0 ? downhill.Sum(x => x.EffectiveVerticalMeters) : st.DescentMeters;
                D1.Value = vertical.ToString("0", Cs);
                if (AnalysisPending())
                {
                    // the numbers of the day are older than what happened (the screen was locked): no stale values meanwhile
                    Tile2.Value = "…";
                    D1.Value = "…";
                }
                D2.Value = maxKmh.ToString("0", Cs);
                // on skis = the runs only, without lifts and transfers; the whole distance under it
                D3.Value = AnalysisPending() ? "…" : (downhill.Sum(x => x.DistanceMeters) / 1000.0).ToString("0.0", Cs);
                D4.Value = avgKmh.ToString("0.0", Cs);
                D5.Value = (st.DistanceMeters / 1000.0).ToString("0.0", Cs);
            }
            else
            {
                Tile2.Value = (st.DistanceMeters / 1000.0).ToString("0.0", Cs);
                D1.Value = st.AscentMeters.ToString("0", Cs);
                D2.Value = st.DescentMeters.ToString("0", Cs);
                D3.Value = maxKmh.ToString("0", Cs);
                D4.Value = avgKmh.ToString("0.0", Cs);
                D5.Value = st.MinAltitude.HasValue ? st.MinAltitude.Value.ToString("0", Cs) : "–";
                D6.Value = st.MaxAltitude.HasValue ? st.MaxAltitude.Value.ToString("0", Cs) : "–";
            }

            UpdateTrack();
            UpdateLiveChip();
        }

        /// <summary>The state of the skier (lift A2 64 %, queue, run ...) as a small label under the GPS bars.</summary>
        private void UpdateLiveChip()
        {
            var text = Vm.TrackingStatus == TrackingSessionStatus.Running && RecordingModes.UsesRunAnalysis(Vm.CurrentMode)
                ? GpxSkiTracker.Tiles.TileContent.LiveLine(Vm.LiveState) : string.Empty;
            if (AnalysisPending()) text = "probíhá analýza…";
            LiveChipText.Text = text;
            LiveChip.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string FormatTime(TimeSpan t)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }

        // ---- GPS warmup ----

        private void Warmup_Click(object sender, RoutedEventArgs e)
        {
            Vm.ToggleWarmup();
            SyncWarmup();
        }

        private void SyncWarmup()
        {
            var on = Vm.IsWarmupActive;
            WarmupButton.Content = on ? "GPS se zahřívá" : "zahřát GPS";
            if (on) WarmupButton.BorderBrush = (System.Windows.Media.Brush)Application.Current.Resources["GstGoBrush"];
            else WarmupButton.ClearValue(System.Windows.Controls.Control.BorderBrushProperty);
        }

        /// <summary>A recording on skis whose day is being analysed again (after the lock screen, a run that just ended).</summary>
        private static bool AnalysisPending()
        {
            return Vm.TrackingStatus != TrackingSessionStatus.Stopped && RecordingModes.UsesRunAnalysis(Vm.CurrentMode)
                && GpxSkiTracker.Analysis.AnalysisService.UseV2 && Vm.LiveAnalysisPending && Vm.Samples.Count >= 2;
        }

        // ---- track drawn on the map while recording ----

        private void UpdateTrack()
        {
            var samples = Vm.Samples;
            var start = Vm.CurrentSessionStartIndex;
            var count = samples.Count;
            if (count <= start) { RemoveTrack(); return; }
            var sections = Vm.ArchivedTrackAnalysisSections == null ? new List<SkiSection>() : Vm.ArchivedTrackAnalysisSections.OrderBy(x => x.StartUtc).ToList();
            var signature = sections.Count == 0 ? 0 : sections.Count * 31L + sections[sections.Count - 1].EndUtc.Ticks;
            if (count == _trackSampleCount && signature == _trackSections) return;
            if ((DateTime.UtcNow - _lastTrackDraw) < TimeSpan.FromSeconds(5)) return;
            _trackSampleCount = count;
            _trackSections = signature;
            _lastTrackDraw = DateTime.UtcNow;

            // fixes on their own time, the bad ones out, cut where nothing is known of the way (no straight lines across the resort)
            var pts = TrackPath.Clean(samples, start, TrackPath.LiveMaxAccuracyMeters);
            if (pts.Count < 2) return;
            var breaks = TrackPath.Breaks(pts);
            var step = (int)Math.Ceiling(pts.Count / (double)TrackMaxPoints);
            var thin = new List<GpsSample>();
            for (var i = 0; i < pts.Count; i += step) thin.Add(pts[i]);
            if ((pts.Count - 1) % step != 0) thin.Add(pts[pts.Count - 1]);

            // coloured like the Detail page: runs red, lifts blue, queues amber ...; the end the analysis has not reached by the live state
            var ski = RecordingModes.UsesRunAnalysis(Vm.CurrentMode);
            var liveColor = ski ? TrackPath.LiveColor(Vm.LiveState.Kind) : TrackPath.RunColor;
            var lines = new List<MapLine>();
            foreach (var piece in TrackPath.Pieces(thin, breaks))
            {
                var k = 0;
                var run = new List<GpsSample>();
                System.Windows.Media.Color runColor = liveColor;
                var runWidth = 5f;
                foreach (var p in piece)
                {
                    while (k < sections.Count && sections[k].EndUtc <= p.UtcTimestamp) k++;
                    var inSection = ski && k < sections.Count && sections[k].StartUtc <= p.UtcTimestamp;
                    var color = inSection ? TrackPath.SectionColor(sections[k]) : ski && k >= sections.Count && sections.Count > 0 ? liveColor : ski ? liveColor : TrackPath.RunColor;
                    var width = inSection ? TrackPath.SectionWidth(sections[k]) : 5f;
                    if (run.Count > 0 && (color != runColor || width != runWidth))
                    {
                        run.Add(p);   // the pieces meet at this point
                        AddTrackLine(lines, run, runColor, runWidth);
                        run = new List<GpsSample>();
                    }

                    runColor = color;
                    runWidth = width;
                    run.Add(p);
                }

                AddTrackLine(lines, run, runColor, runWidth);
            }

            if (lines.Count == 0) return;
            _trackDrawn = true;
            Map.PostToRenderThread(() => Map.Overlays.SetLines("track", lines));
        }

        private long _trackSections;

        private static void AddTrackLine(List<MapLine> lines, List<GpsSample> pts, System.Windows.Media.Color c, float width)
        {
            if (pts.Count < 2) return;
            lines.Add(new MapLine
            {
                Lat = pts.Select(p => p.Latitude).ToArray(), Lon = pts.Select(p => p.Longitude).ToArray(), Width = width,
                R = c.R / 255f, G = c.G / 255f, B = c.B / 255f, A = 1f,
                CasingWidth = width + 3, CasingR = 0, CasingG = 0, CasingB = 0, CasingA = 0.6f
            });
        }

        private void RemoveTrack()
        {
            _trackSampleCount = -1;
            if (!_trackDrawn) return;
            _trackDrawn = false;
            Map.PostToRenderThread(() => Map.Overlays.RemoveLines("track"));
        }

        // ---- sensors for the map ----

        private void StartLocation()
        {
            try
            {
                _geolocator = new Geolocator { DesiredAccuracy = PositionAccuracy.High, MovementThreshold = 0, ReportInterval = 1000 };
                _geolocator.PositionChanged += Geolocator_PositionChanged;
                _geolocator.StatusChanged += Geolocator_StatusChanged;
            }
            catch (Exception ex)
            {
                ShowBanner("Polohu se nepodařilo zapnout: " + ex.Message, null, null, 0);
            }
        }

        private void StopLocation()
        {
            if (_geolocator == null) return;
            _geolocator.PositionChanged -= Geolocator_PositionChanged;
            _geolocator.StatusChanged -= Geolocator_StatusChanged;
            _geolocator = null;
        }

        private void Geolocator_StatusChanged(Geolocator sender, StatusChangedEventArgs args)
        {
            var disabled = args.Status == PositionStatus.Disabled;
            Dispatcher.BeginInvoke(() =>
            {
                _locationOff = disabled;
                if (disabled)
                {
                    GpsBars.ShowNoPosition();
                    ShowBanner("Poloha je vypnutá. Zapni ji v nastavení telefonu.", "nastavení polohy",
                        () => { var ignored = Windows.System.Launcher.LaunchUriAsync(new Uri("ms-settings-location:")); }, 0);
                }
                else if (BannerButton.Visibility == Visibility.Visible)
                {
                    HideBanner();
                }
            });
        }

        private void Geolocator_PositionChanged(Geolocator sender, PositionChangedEventArgs args)
        {
            var c = args.Position.Coordinate;
            var lat = c.Point.Position.Latitude;
            var lon = c.Point.Position.Longitude;
            Map.UpdatePosition(lat, lon, c.Accuracy, c.Speed ?? -1, c.Heading ?? -1, c.Timestamp);

            var rawSpeed = c.Speed ?? double.NaN;   // the receiver reports NaN until it has a speed ("Není číslo" in the tile)
            var hasSpeed = !double.IsNaN(rawSpeed) && !double.IsInfinity(rawSpeed) && rawSpeed >= 0;
            var speedKmh = hasSpeed ? rawSpeed * 3.6 : 0.0;
            var alt = c.Point.Position.Altitude;
            var accuracy = c.Accuracy;
            Dispatcher.BeginInvoke(() =>
            {
                GpsBars.Update(accuracy);
                CheckResort(lat, lon);
                if (hasSpeed) SpeedTile.Value = speedKmh.ToString("0.0", Cs);
                _geoAltitude = double.IsNaN(alt) ? (double?)null : alt;
                if (!_centered)
                {
                    _centered = true;
                    UpdateFollowAnchor();
                    Map.CenterOn(lat, lon, 16);
                    Map.FollowPosition = true;
                }
            });
        }

        // ---- Slopes friends (location sharing, docs\slopes\cards\Q11 chapter 7) ----

        private void StartFriends()
        {
            if (_friendsLayer == null) _friendsLayer = new GpxSkiTracker.Slopes.FriendsLayer(Map);
            GpxSkiTracker.Slopes.SlopesBeacon.FriendsChanged += Friends_Changed;
            GpxSkiTracker.Slopes.SlopesBeacon.StatusChanged += Friends_Changed;
            GpxSkiTracker.Slopes.FriendsLayer.AvatarLoaded += Friends_Changed;
            ShowFriends();
        }

        private void StopFriends()
        {
            GpxSkiTracker.Slopes.SlopesBeacon.FriendsChanged -= Friends_Changed;
            GpxSkiTracker.Slopes.SlopesBeacon.StatusChanged -= Friends_Changed;
            GpxSkiTracker.Slopes.FriendsLayer.AvatarLoaded -= Friends_Changed;
        }

        private void Friends_Changed(object sender, EventArgs e)
        {
            ShowFriends();
        }

        private void ShowFriends()
        {
            var share = GpxSkiTracker.Slopes.SlopesAccount.LocationShare;
            if (!share)
            {
                FriendsChip.Visibility = Visibility.Collapsed;
                if (_friendsLayer != null) _friendsLayer.Clear();
                return;
            }

            if (_friendsLayer != null) _friendsLayer.Update();
            var friends = GpxSkiTracker.Slopes.SlopesBeacon.Friends;
            var count = friends.Count;
            var who = count == 0 ? "žádný přítel poblíž" : count == 1 ? "1 přítel na mapě" : count + (count < 5 ? " přátelé na mapě" : " přátel na mapě");
            string text;
            var dot = "GstSubtleBrush";
            switch (GpxSkiTracker.Slopes.SlopesBeacon.Status)
            {
                case GpxSkiTracker.Slopes.BeaconStatus.Sharing:
                    text = "sdílíš polohu · " + who;
                    dot = "GstGoBrush";
                    break;
                case GpxSkiTracker.Slopes.BeaconStatus.OutsideResort:
                    text = "mimo středisko, poloha se nesdílí · " + who;
                    break;
                case GpxSkiTracker.Slopes.BeaconStatus.Error:
                    text = "sdílení: " + (GpxSkiTracker.Slopes.SlopesBeacon.LastError ?? "chyba") + " · " + who;
                    dot = "GstStopBrush";
                    break;
                default:
                    text = (Vm.TrackingStatus == TrackingSessionStatus.Stopped ? "poloha se sdílí při záznamu · " : "sdílení čeká na polohu · ") + who;
                    break;
            }
            FriendsChipText.Text = text;
            FriendsChipDot.Fill = (System.Windows.Media.Brush)Application.Current.Resources[dot];
            FriendsChip.Visibility = Visibility.Visible;
        }

        /// <summary>The result of a download or upload that ended while Záznam is open (not the quiet "nothing new").</summary>
        private void Sync_StateChanged(object sender, EventArgs e)
        {
            var status = GpxSkiTracker.Slopes.SlopesSync.Status;
            if (GpxSkiTracker.Slopes.SlopesSync.IsRunning || string.IsNullOrEmpty(status)) return;
            if (status.StartsWith("Nahr") || status.StartsWith("Staženo") || status.Contains("nezdařilo") || status.StartsWith("Slopes už"))
            {
                ShowBanner(status, null, null, 8);
            }
        }

        private void FriendsChip_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            NavigationService.Navigate(new Uri("/AccountPage.xaml", UriKind.Relative));
        }

        private void Map_MapTapped(object sender, MapyCzWpSilverlight.MapTapEventArgs e)
        {
            if (e.Picks == null || _friendsLayer == null) return;
            foreach (var pick in e.Picks)
            {
                if (pick.Source != "marker:" + GpxSkiTracker.Slopes.FriendsLayer.MarkerSet) continue;
                var f = _friendsLayer.FriendAt(pick.PoiId);
                if (f == null) continue;
                e.Handled = true;
                var ago = DateTime.UtcNow - f.SeenUtc;
                var when = ago.TotalMinutes < 1 ? "právě teď" : ago.TotalMinutes < 60 ? "před " + (int)ago.TotalMinutes + " min" : "před " + (int)ago.TotalHours + " h";
                var state = f.State == "paused" ? "má pauzu" : f.State == "ended" ? "ukončil záznam" : "nahrává";
                var name = string.IsNullOrWhiteSpace(f.Name) ? f.Label : f.Name;
                ShowBanner(name + " · " + state + " · " + when + " · " + f.Elevation.ToString("0", Cs) + " m", null, null, 6);
                return;
            }
        }

        /// <summary>A tap on a POI icon opens the place in the Mapy.cz app, when the app has been run on this phone (it registers itself in the shared Documents\MapyCzCache).</summary>
        private async void EnableMapyCzLink()
        {
            try { await Map.EnableMapyCzLinkIfInstalledAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("EnableMapyCzLink: " + ex.Message); }
        }

        private void StartCompass()
        {
            try
            {
                _compass = Compass.GetDefault();
                if (_compass == null) return;
                _compass.ReportInterval = Math.Max(_compass.MinimumReportInterval, 100);
                _compass.ReadingChanged += Compass_ReadingChanged;
            }
            catch { _compass = null; }
        }

        private void StopCompass()
        {
            if (_compass == null) return;
            _compass.ReadingChanged -= Compass_ReadingChanged;
            _compass.ReportInterval = 0;
            _compass = null;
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
            Dispatcher.BeginInvoke(() => Map.UpdateHeading(heading, quality));
        }

        // ---- resort layer (Ski mode): lifts and runs of the resort you are in, downloaded on first visit ----

        private async void CheckResort(double lat, double lon)
        {
            if (_resortChecking || Vm.CurrentMode != RecordingMode.Ski) return;
            if ((DateTime.UtcNow - _lastResortCheck) < TimeSpan.FromMinutes(2)) return;
            _lastResortCheck = DateTime.UtcNow;
            _resortChecking = true;
            try
            {
                var entry = await GpxSkiTracker.Resorts.ResortService.EnsureForPositionAsync(lat, lon);
                if (Vm.CurrentMode != RecordingMode.Ski) return;
                if (entry == null) { ClearResort(); return; }
                if (_layerResortId == entry.Id) return;
                var geometry = await System.Threading.Tasks.Task.Run(() => GpxSkiTracker.Resorts.ResortService.LoadGeometry(entry));
                if (geometry == null) return;
                GpxSkiTracker.Resorts.ResortLayer.Draw(Map, geometry);
                _layerResortId = entry.Id;
                ShowBanner("Středisko: " + entry.Name, null, null, 5);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("CheckResort: " + ex.Message);
            }
            finally
            {
                _resortChecking = false;
            }
        }

        private void ClearResort()
        {
            if (_layerResortId == null) return;
            _layerResortId = null;
            GpxSkiTracker.Resorts.ResortLayer.Clear(Map);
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

        private void Follow_Click(object sender, RoutedEventArgs e)
        {
            UpdateFollowAnchor();
            Map.FollowPosition = true;
        }

        /// <summary>The followed position sits in the middle of the part of the map that is visible above the panel.</summary>
        private void UpdateFollowAnchor()
        {
            var h = LayoutRoot.ActualHeight;
            if (h < 100) return;
            var fraction = (h - Panel.ActualHeight - NavBar.ActualHeight) / 2 / h;
            Map.FollowAnchorFraction = Math.Max(0.1, Math.Min(0.9, fraction));
        }

        // ---- message line ----

        private DispatcherTimer _bannerTimer;

        private void ShowBanner(string text, string buttonText, Action action, int seconds)
        {
            BannerText.Text = text;
            _bannerAction = action;
            BannerButton.Content = buttonText;
            BannerButton.Visibility = string.IsNullOrEmpty(buttonText) ? Visibility.Collapsed : Visibility.Visible;
            BannerBorder.Visibility = Visibility.Visible;
            if (_bannerTimer != null) _bannerTimer.Stop();
            if (seconds > 0)
            {
                _bannerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                _bannerTimer.Tick += (s, e) => { _bannerTimer.Stop(); if (!_locationOff) HideBanner(); };
                _bannerTimer.Start();
            }
        }

        private void HideBanner()
        {
            BannerBorder.Visibility = Visibility.Collapsed;
            _bannerAction = null;
        }

        private void BannerButton_Click(object sender, RoutedEventArgs e)
        {
            var action = _bannerAction;
            if (action != null) action();
        }

        // ---- two-height panel ----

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
            var stopped = Vm.TrackingStatus == TrackingSessionStatus.Stopped;
            AnimatePanelHeight(large ? PanelLargeHeight : (stopped ? PanelStoppedHeight : PanelRunningHeight));
        }

        private void AnimatePanelHeight(double to)
        {
            var anim = new System.Windows.Media.Animation.DoubleAnimation { To = to, Duration = TimeSpan.FromMilliseconds(200) };
            System.Windows.Media.Animation.Storyboard.SetTarget(anim, Panel);
            System.Windows.Media.Animation.Storyboard.SetTargetProperty(anim, new PropertyPath("Height"));
            var sb = new System.Windows.Media.Animation.Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
        }
    }
}
