using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows.Threading;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using System.Windows.Shapes;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.Services;
using GpxSkiTracker.Controls;
using GpxSkiTracker.ViewModels;
using MapyCzWpClientRT.Terrain3D;
using Microsoft.Phone.Controls;

namespace GpxSkiTracker
{
    /// <summary>
    /// Detail dne (F6): the whole day on the 3D map (track coloured by section type), a two-height panel with the numbers, a timeline of the
    /// sections, the altitude graph and the list of runs. Tapping a run (or a block of the timeline) highlights it everywhere.
    /// </summary>
    public partial class DetailPage : PhoneApplicationPage
    {
        private const double PanelSmallHeight = 350;
        private const double PxPerSecond = 0.5;      // width of a block on the tape per second of its duration ...
        private const double MinBlock = 28;          // ... but never narrower than this
        private const double MaxBlock = 120;         // ... and never wider (an hour of rest is not an hour of scrolling)
        private static readonly double[] RunSpeeds = { 10, 30, 100 };      // x real time on the runs (buttons >, >>, >>>)
        private static readonly double[] OtherSpeeds = { 30, 90, 300 };     // lifts, queues, stops, transfers; long rests and gaps are skipped quickly
        private int _speedLevel = 1;
        private bool _autoFollow = true;
        private double _lastLat, _lastLon;
        private const double PanelLargeHeight = 600;
        private const int MaxLinePoints = 400;
        // The map draws at most 12 000 line segments in all (casings first, then the strokes: when the budget runs out the strokes are lost and only the
        // black casings remain). The day is therefore simplified (Douglas-Peucker: curves stay, straight and standing parts lose their points) to
        // about this many segments; the resort layer needs its share too.
        private const int DayLineBudget = 5000;
        private readonly Dictionary<SkiSection, List<GpsSample>> _simplified = new Dictionary<SkiSection, List<GpsSample>>();
        private List<GpsSample> _simplifiedAll = new List<GpsSample>();

        private static readonly CultureInfo Cs = new CultureInfo("cs-CZ");

        private ArchivedTrackItem _item;
        private List<GpsSample> _pts = new List<GpsSample>();
        private List<SkiSection> _sections = new List<SkiSection>();
        private readonly Dictionary<SkiSection, string> _titles = new Dictionary<SkiSection, string>();
        private readonly Dictionary<SkiSection, Border> _rows = new Dictionary<SkiSection, Border>();
        private sealed class TapeItem
        {
            public SkiSection Section;
            public DateTime Start, End;
            public double X0, Width;
            public Rectangle Rect;
        }

        private readonly List<TapeItem> _tape = new List<TapeItem>();
        private readonly TranslateTransform _shift = new TranslateTransform();
        private double _tapeLength;
        private double _pos;                  // the play head on the tape, px from its start
        private TapeItem _current;
        private SkiSection _selected;         // the section under the play head
        private DispatcherTimer _timer;
        private Stopwatch _clock;
        private bool _playing;
        private Rectangle _graphBand;
        private Rectangle _graphCursor;
        private DateTime _t0, _t1;
        private bool _loaded;
        private bool _panelLarge;
        private Point _headerDown;

        public DetailPage()
        {
            InitializeComponent();
            Map.FollowChanged += (a, b) => { if (!Map.FollowPosition) _followOn = false; };
        }

        private static MainViewModel Vm { get { return App.ViewModel; } }

        // ---- lifecycle ----

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            if (_loaded) return;   // back from another page: everything is still here
            string file;
            if (!NavigationContext.QueryString.TryGetValue("file", out file)) { Fail("Záznam nebyl nalezen."); return; }
            _item = Vm.ArchivedTracks.FirstOrDefault(i => i != null && i.FileName == file);
            if (_item == null) { Fail("Záznam nebyl nalezen."); return; }
            _loaded = true;

            try { Map.MapStyle = AppSettings.MapStyle; } catch { }
            EnableMapyCzLink();
            UpdateIcon3D();
            DayText.Text = _item.DayTitleText;
            LabelText.Text = _item.Label ?? string.Empty;
            LabelText.Visibility = string.IsNullOrWhiteSpace(_item.Label) ? Visibility.Collapsed : Visibility.Visible;
            ModeText.Text = _item.ModeText;
            var info = _item.DayInfoText;
            DayInfoText.Text = info;
            DayInfoText.Visibility = string.IsNullOrEmpty(info) ? Visibility.Collapsed : Visibility.Visible;
            SlopesText.Text = _item.SlopesBadgeText;
            SlopesText.Visibility = string.IsNullOrEmpty(_item.SlopesBadgeText) ? Visibility.Collapsed : Visibility.Visible;
            StatusText.Text = "načítám záznam…";
            StatusText.Visibility = Visibility.Visible;

            IList<GpsSample> all = null;
            List<SkiSection> sections = null;
            try
            {
                var ski = RecordingModes.UsesRunAnalysis(_item.Mode);
                await Task.Run(() =>
                {
                    all = Vm.LoadArchivedSamples(file);
                    if (ski && all.Count > 1)
                    {
                        var result = GpxSkiTracker.Analysis.AnalysisService.Analyze(MainViewModel.ToTrackPoints(all), _item.Mode, file, null);
                        sections = result.Sections.ToList();
                    }
                });
            }
            catch (Exception ex)
            {
                Fail("Záznam se nepodařilo načíst: " + ex.Message);
                return;
            }

            if (all == null || all.Count == 0) { Fail("Záznam neobsahuje žádné body."); return; }
            Show(all, sections ?? new List<SkiSection>());
        }

        protected override void OnBackKeyPress(CancelEventArgs e)
        {
            if (_panelLarge) { SetPanelLarge(false); e.Cancel = true; return; }
            base.OnBackKeyPress(e);
        }

        /// <summary>A tap on a POI icon opens the place in the Mapy.cz app, when the app has been run on this phone.</summary>
        private async void EnableMapyCzLink()
        {
            try { await Map.EnableMapyCzLinkIfInstalledAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("EnableMapyCzLink: " + ex.Message); }
        }

        private void Fail(string text)
        {
            StatusText.Text = text;
            StatusText.Visibility = Visibility.Visible;
        }

        // ---- show the day ----

        private List<DateTime> _breaks = new List<DateTime>();

        private void Show(IList<GpsSample> all, List<SkiSection> sections)
        {
            StatusText.Visibility = Visibility.Collapsed;
            // on the time of the fix, as the analysis (fixes handed over in a batch share one recording time); a fix seen twice is drawn once;
            // the line is cut where a fix jumps far or the recording has a hole (no straight lines across the resort)
            _pts = TrackPath.Clean(all, 0, 50);
            _breaks = TrackPath.Breaks(_pts);
            _sections = sections.Where(s => s != null).OrderBy(s => s.StartUtc).ToList();
            if (_pts.Count < 2) { Fail("Záznam má příliš málo přesných bodů."); return; }
            _t0 = _pts[0].UtcTimestamp;
            _t1 = _pts[_pts.Count - 1].UtcTimestamp;

            var ski = RecordingModes.UsesRunAnalysis(_item.Mode);
            var st = new LiveSessionStats();
            st.Update(all, 0, DateTime.UtcNow);
            var total = _t1 - _t0;
            var downhill = _sections.Where(s => s.Type == SkiSectionType.Downhill).ToList();
            var km = (st.DistanceMeters / 1000.0).ToString("0.0", Cs);
            var avg = (st.AverageMovingSpeedMetersPerSecond * 3.6).ToString("0.0", Cs);
            var max = (st.MaxSpeedMetersPerSecond * 3.6).ToString("0", Cs);

            if (ski)
            {
                var vertical = downhill.Count > 0 ? downhill.Sum(s => s.EffectiveVerticalMeters) : st.DescentMeters;
                Set(Tile1, downhill.Count > 0 ? "vertikála" : "klesání", vertical.ToString("N0", Cs), "m");
                Set(Tile2, "jízdy", downhill.Count.ToString(Cs), "");
                Set(Tile3, downhill.Count > 0 ? "na lyžích" : "vzdálenost", downhill.Count > 0 ? (downhill.Sum(s => s.DistanceMeters) / 1000.0).ToString("0.0", Cs) : km, "km");
                Set(M1, "čas celkem", FormatTime(total), "");
                Set(M2, "čas sjezdů", FormatTime(TimeSpan.FromSeconds(downhill.Sum(s => s.Duration.TotalSeconds))), "");
                Set(M3, "max. rychlost", max, "km/h");
            }
            else
            {
                Set(Tile1, "vzdálenost", km, "km");
                Set(Tile2, "stoupání", st.AscentMeters.ToString("N0", Cs), "m");
                Set(Tile3, "klesání", st.DescentMeters.ToString("N0", Cs), "m");
                Set(M1, "čas celkem", FormatTime(total), "");
                Set(M2, "čas v pohybu", FormatTime(st.ActiveTime), "");
                Set(M3, "max. rychlost", max, "km/h");
            }
            Set(M4, "průměrná rychlost", avg, "km/h");
            if (ski && downhill.Count > 0) Set(M4, "vzdálenost celkem", km, "km");   // with lifts and transfers; the runs alone are above
            Set(M5, "nejnižší bod", st.MinAltitude.HasValue ? st.MinAltitude.Value.ToString("0", Cs) : "–", "m");
            Set(M6, "nejvyšší bod", st.MaxAltitude.HasValue ? st.MaxAltitude.Value.ToString("0", Cs) : "–", "m");
            if (ski && _sections.Any(s => s.Kind != SkiSectionKind.None))
            {
                var queue = TimeSpan.FromSeconds(_sections.Where(s => s.Kind == SkiSectionKind.LiftQueue).Sum(s => s.Duration.TotalSeconds));
                Set(M5, "čas ve frontách", FormatTime(queue), "");
            }

            // titles: jízda 1, 2, ... for runs; the kind of the section for the rest (analyzer V2 knows lifts, queues, stops)
            var run = 0;
            foreach (var s in _sections)
            {
                switch (s.Kind)
                {
                    case SkiSectionKind.Run: run++; _titles[s] = "jízda " + run; break;
                    case SkiSectionKind.Lift: _titles[s] = string.IsNullOrEmpty(s.LiftName) ? "výjezd" : "výjezd · " + s.LiftName; break;
                    case SkiSectionKind.Climb: _titles[s] = "výstup pěšky"; break;
                    case SkiSectionKind.LiftQueue: _titles[s] = string.IsNullOrEmpty(s.LiftName) ? "fronta na lanovku" : "fronta · " + s.LiftName; break;
                    case SkiSectionKind.TopStop: _titles[s] = "zastávka nahoře"; break;
                    case SkiSectionKind.Transition: _titles[s] = "přezouvání"; break;
                    case SkiSectionKind.Rest: _titles[s] = "pauza"; break;
                    case SkiSectionKind.Glide: case SkiSectionKind.Walk: _titles[s] = "přechod"; break;
                    case SkiSectionKind.NoData: _titles[s] = "bez záznamu"; break;
                    default:
                        switch (s.Type)
                        {
                            case SkiSectionType.Downhill: run++; _titles[s] = "jízda " + run; break;
                            case SkiSectionType.Uphill: _titles[s] = "výjezd"; break;
                            case SkiSectionType.Waiting: _titles[s] = "čekání"; break;
                            default: _titles[s] = "přesun"; break;
                        }
                        break;
                }
            }

            var hasSections = _sections.Count > 0;
            RunsTitle.Visibility = RunsPanel.Visibility = hasSections ? Visibility.Visible : Visibility.Collapsed;
            if (hasSections) BuildRuns();
            DrawGraph();
            if (ski) DrawResort();
            FitMap();
            SimplifyDay();
            DrawTrack();
            BuildTape();
            ScrubRow.Visibility = InfoPanel.Visibility = Visibility.Visible;
            var first = _tape.FirstOrDefault(t => t.Section != null && (t.Section.Kind == SkiSectionKind.Lift || t.Section.Type == SkiSectionType.Uphill))
                        ?? _tape.FirstOrDefault(t => t.Section != null && t.Section.Type == SkiSectionType.Downhill) ?? _tape[0];
            UpdateSpeedButtons();
            SetPos(first.X0, false);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            StopPlaying();
            if (_trailTimer != null) _trailTimer.Stop();
            base.OnNavigatedFrom(e);
        }

        private static void Set(StatTile tile, string label, string value, string unit)
        {
            tile.Label = label;
            tile.Value = value;
            tile.Unit = unit;
        }

        private static string FormatTime(TimeSpan t)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }

        // ---- section colours ----

        private static Color SectionColor(SkiSection s)
        {
            return TrackPath.SectionColor(s);   // the same colours as the live line on the Záznam page
        }

        private static string SectionKey(SkiSection s)
        {
            switch (s.Kind)
            {
                case SkiSectionKind.LiftQueue: return "day-queue";
                case SkiSectionKind.TopStop: case SkiSectionKind.Transition: return "day-top";
                case SkiSectionKind.Rest: return "day-wait";
                case SkiSectionKind.NoData: return "day-nodata";
            }

            switch (s.Type)
            {
                case SkiSectionType.Downhill: return "day-down";
                case SkiSectionType.Uphill: return "day-up";
                case SkiSectionType.Waiting: return "day-wait";
                default: return "day-move";
            }
        }

        // ---- map ----

        private List<GpsSample> SamplesOf(SkiSection s)
        {
            var from = IndexAt(s.StartUtc);
            if (_pts[from].UtcTimestamp < s.StartUtc && from < _pts.Count - 1) from++;
            var to = IndexAt(s.EndUtc);
            var list = new List<GpsSample>();
            for (var i = from; i <= to; i++) list.Add(_pts[i]);
            return list;
        }

        /// <summary>The last point at or before the time (the first one when the time is before the day).</summary>
        private int IndexAt(DateTime t)
        {
            int lo = 0, hi = _pts.Count - 1;
            while (lo < hi)
            {
                var mid = (lo + hi + 1) / 2;
                if (_pts[mid].UtcTimestamp <= t) lo = mid; else hi = mid - 1;
            }
            return lo;
        }

        /// <summary>The points as lines, cut at the breaks of the day (jumps, holes in the recording).</summary>
        private List<MapLine> MakeLines(IList<GpsSample> pts, Color c, float width, bool halo)
        {
            var lines = new List<MapLine>();
            foreach (var piece in TrackPath.Pieces(pts, _breaks))
            {
                var line = MakeLine(piece, c, width, halo);
                if (line != null) lines.Add(line);
            }

            return lines;
        }

        private static MapLine MakeLine(IList<GpsSample> pts, Color c, float width, bool halo)
        {
            if (pts.Count < 2) return null;
            var step = (int)Math.Ceiling(pts.Count / (double)Math.Max(MaxLinePoints, 4000));   // only a safety net, the points are simplified before
            var lat = new List<double>();
            var lon = new List<double>();
            for (var i = 0; i < pts.Count; i += step) { lat.Add(pts[i].Latitude); lon.Add(pts[i].Longitude); }
            if ((pts.Count - 1) % step != 0) { lat.Add(pts[pts.Count - 1].Latitude); lon.Add(pts[pts.Count - 1].Longitude); }
            return new MapLine
            {
                Lat = lat.ToArray(), Lon = lon.ToArray(), Width = width,
                R = c.R / 255f, G = c.G / 255f, B = c.B / 255f, A = 1f,
                CasingWidth = halo ? width + 8 : width + 3,
                CasingR = halo ? 1f : 0f, CasingG = halo ? 1f : 0f, CasingB = halo ? 1f : 0f, CasingA = halo ? 1f : 0.55f
            };
        }

        private void SimplifyDay()
        {
            _simplified.Clear();
            var tolerances = new[] { 1.0, 2.0, 3.0, 5.0, 8.0, 15.0 };
            foreach (var tol in tolerances)
            {
                _simplified.Clear();
                var total = 0;
                if (_sections.Count == 0)
                {
                    _simplifiedAll = Simplify(_pts, tol);
                    total = _simplifiedAll.Count;
                }
                else
                {
                    foreach (var sec in _sections)
                    {
                        var list = Simplify(SamplesOf(sec), tol);
                        _simplified[sec] = list;
                        total += Math.Max(0, list.Count - 1);
                    }
                }

                if (total <= DayLineBudget) break;
            }
        }

        /// <summary>Douglas-Peucker on a local plane: keeps the points that bend the line by more than tolM metres.</summary>
        private static List<GpsSample> Simplify(IList<GpsSample> pts, double tolM)
        {
            var n = pts.Count;
            if (n <= 2) return new List<GpsSample>(pts);
            var cos = Math.Cos(pts[0].Latitude * Math.PI / 180);
            var xs = new double[n];
            var ys = new double[n];
            for (var i = 0; i < n; i++) { xs[i] = pts[i].Longitude * 111320.0 * cos; ys[i] = pts[i].Latitude * 111320.0; }
            var keep = new bool[n];
            keep[0] = keep[n - 1] = true;
            var stack = new Stack<int[]>();
            stack.Push(new[] { 0, n - 1 });
            while (stack.Count > 0)
            {
                var range = stack.Pop();
                int a = range[0], b = range[1];
                if (b <= a + 1) continue;
                double dx = xs[b] - xs[a], dy = ys[b] - ys[a];
                var len2 = dx * dx + dy * dy;
                double best = -1;
                var at = -1;
                for (var i = a + 1; i < b; i++)
                {
                    double d;
                    if (len2 < 1e-9) { var ex = xs[i] - xs[a]; var ey = ys[i] - ys[a]; d = Math.Sqrt(ex * ex + ey * ey); }
                    else d = Math.Abs(dx * (ys[a] - ys[i]) - (xs[a] - xs[i]) * dy) / Math.Sqrt(len2);
                    if (d > best) { best = d; at = i; }
                }

                if (best > tolM && at > 0)
                {
                    keep[at] = true;
                    stack.Push(new[] { a, at });
                    stack.Push(new[] { at, b });
                }
            }

            var result = new List<GpsSample>();
            for (var i = 0; i < n; i++) if (keep[i]) result.Add(pts[i]);
            return result;
        }

        private static readonly string[] TrackKeys = { "day-all", "day-down", "day-up", "day-wait", "day-move", "day-queue", "day-top", "day-nodata" };

        /// <summary>Draws the day coloured by section type; with upTo only what the play head has already passed.</summary>
        private void DrawTrack(DateTime? upTo = null)
        {
            var groups = new Dictionary<string, List<MapLine>>();
            if (_sections.Count == 0)
            {
                var accent = Color.FromArgb(255, 237, 69, 69);
                var all = MakeLines(upTo.HasValue ? _simplifiedAll.Where(x => x.UtcTimestamp <= upTo.Value).ToList() : _simplifiedAll, accent, 5, false);
                if (all.Count > 0) groups["day-all"] = all;
            }
            else
            {
                foreach (var sec in _sections)
                {
                    if (upTo.HasValue && sec.StartUtc >= upTo.Value) break;
                    var width = sec.Type == SkiSectionType.Downhill ? 5f : sec.Type == SkiSectionType.Uphill ? 4f : 3f;
                    List<GpsSample> samples;
                    if (!_simplified.TryGetValue(sec, out samples)) continue;
                    if (upTo.HasValue && sec.EndUtc > upTo.Value) samples = samples.Where(x => x.UtcTimestamp <= upTo.Value).ToList();
                    var lines = MakeLines(samples, SectionColor(sec), width, false);
                    if (lines.Count == 0) continue;
                    var key = SectionKey(sec);
                    if (!groups.ContainsKey(key)) groups[key] = new List<MapLine>();
                    groups[key].AddRange(lines);
                }
            }

            Map.PostToRenderThread(() =>
            {
                foreach (var key in TrackKeys)
                {
                    List<MapLine> lines;
                    if (groups.TryGetValue(key, out lines) && lines.Count > 0) Map.Overlays.SetLines(key, lines);
                    else Map.Overlays.RemoveLines(key);
                }
            });
        }

        // ---- "only what was passed" mode: the trail is redrawn at most every 300 ms (every change of a line set re-meshes all the lines, doing it per touch event garbled the map) ----

        private bool _passedOnly;
        private bool _trailDirty;
        private DispatcherTimer _trailTimer;

        private void Passed_Click(object sender, RoutedEventArgs e)
        {
            _passedOnly = !_passedOnly;
            PassedButton.Content = _passedOnly ? "jen projeté" : "celá stopa";
            PassedButton.Background = (Brush)Application.Current.Resources[_passedOnly ? "PhoneAccentBrush" : "GstChromeBrush"];
            if (_trailTimer == null)
            {
                _trailTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                _trailTimer.Tick += (a, b) =>
                {
                    if (!_trailDirty) return;
                    _trailDirty = false;
                    DrawTrack(TimeOfX(_pos));
                };
            }

            if (_passedOnly) { _trailTimer.Start(); _trailDirty = true; }
            else { _trailTimer.Stop(); _trailDirty = false; DrawTrack(); }
        }

        /// <summary>Lifts and runs of the downloaded resort the day was spent in (nothing when it is not downloaded).</summary>
        private void DrawResort()
        {
            var mid = _pts[_pts.Count / 2];
            var entry = GpxSkiTracker.Resorts.ResortService.FindContaining(mid.Latitude, mid.Longitude);
            if (entry == null || !entry.Downloaded) return;
            var geometry = GpxSkiTracker.Resorts.ResortService.LoadGeometry(entry);
            if (geometry != null) GpxSkiTracker.Resorts.ResortLayer.Draw(Map, geometry);
        }

        private void DrawSelectionOnMap()
        {
            var selected = _selected;
            List<MapLine> halo = null;
            if (selected != null)
            {
                var width = selected.Type == SkiSectionType.Downhill ? 5f : 4f;
                halo = MakeLines(SamplesOf(selected), SectionColor(selected), width, true);
            }
            Map.PostToRenderThread(() =>
            {
                if (halo != null && halo.Count > 0) Map.Overlays.SetLines("day-sel", halo);
                else Map.Overlays.RemoveLines("day-sel");
            });
        }

        /// <summary>Zooms so the whole day fits in the part of the map above the panel.</summary>
        private void FitMap()
        {
            var minLat = _pts.Min(p => p.Latitude); var maxLat = _pts.Max(p => p.Latitude);
            var minLon = _pts.Min(p => p.Longitude); var maxLon = _pts.Max(p => p.Longitude);
            var cLat = (minLat + maxLat) / 2; var cLon = (minLon + maxLon) / 2;
            var latSpan = Math.Max(maxLat - minLat, 0.0005);
            var lonSpan = Math.Max(maxLon - minLon, 0.0005);
            var cos = Math.Max(0.2, Math.Cos(cLat * Math.PI / 180));
            var w = LayoutRoot.ActualWidth > 100 ? LayoutRoot.ActualWidth : 480;
            var h = LayoutRoot.ActualHeight > 100 ? LayoutRoot.ActualHeight : 800;
            var visibleH = h - PanelSmallHeight;
            var zx = Math.Log(w * 0.8 * 360 / (256 * lonSpan), 2);
            var zy = Math.Log(visibleH * 0.7 * 360 * cos / (256 * latSpan), 2);
            var zoom = (int)Math.Max(10, Math.Min(17, Math.Floor(Math.Min(zx, zy))));
            var degPerPx = 360 * cos / (256 * Math.Pow(2, zoom));
            Map.CenterOn(cLat - PanelSmallHeight / 2 * degPerPx, cLon, zoom);   // the map centre sits half a panel below the track centre
        }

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

        // ---- timeline ----

        private double ContentWidth { get { return Math.Max(200, (LayoutRoot.ActualWidth > 100 ? LayoutRoot.ActualWidth : 480) - 48); } }

        private double TapeWidth { get { return TapeBorder.ActualWidth > 20 ? TapeBorder.ActualWidth : ContentWidth + 48; } }

        private void Tape_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            TapeBorder.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
            ApplyShift();
        }

        private static string BlockLabel(SkiSection s, string title)
        {
            switch (s.Kind)
            {
                case SkiSectionKind.Lift: return "výjezd";
                case SkiSectionKind.Climb: return "výstup";
                case SkiSectionKind.LiftQueue: return "fronta";
                case SkiSectionKind.TopStop: return "stop";
                case SkiSectionKind.Transition: return "pásy";
                case SkiSectionKind.Rest: return "pauza";
                case SkiSectionKind.NoData: return "bez dat";
                case SkiSectionKind.Glide: case SkiSectionKind.Walk: return "přesun";
            }

            return s.Type == SkiSectionType.Downhill ? title.Replace("jízda ", "") : string.Empty;
        }

        /// <summary>One block per section (width follows the duration, within limits); a day without sections is one long block.</summary>
        private void BuildTape()
        {
            Tape.Children.Clear();
            _tape.Clear();
            _current = null;
            double x = 0;
            if (_sections.Count > 0)
            {
                foreach (var s in _sections)
                {
                    var width = Math.Max(MinBlock, Math.Min(MaxBlock, s.Duration.TotalSeconds * PxPerSecond));
                    _tape.Add(new TapeItem { Section = s, Start = s.StartUtc, End = s.EndUtc > s.StartUtc ? s.EndUtc : s.StartUtc.AddSeconds(1), X0 = x, Width = width });
                    x += width;
                }
            }
            else
            {
                var width = Math.Max(300, Math.Min(20000, (_t1 - _t0).TotalSeconds * 0.5));
                _tape.Add(new TapeItem { Section = null, Start = _t0, End = _t1, X0 = 0, Width = width });
                x = width;
            }

            _tapeLength = x;
            foreach (var item in _tape)
            {
                Color color = item.Section != null ? SectionColor(item.Section) : Color.FromArgb(255, 112, 112, 122);
                item.Rect = new Rectangle
                {
                    Width = Math.Max(2, item.Width - 2), Height = 48,
                    Fill = new SolidColorBrush(color), Opacity = 0.75,
                    Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 0
                };
                Canvas.SetLeft(item.Rect, item.X0 + 1);
                Canvas.SetTop(item.Rect, 4);
                Tape.Children.Add(item.Rect);

                var label = item.Section != null ? BlockLabel(item.Section, _titles[item.Section]) : string.Empty;
                if (label.Length > 0 && item.Width >= label.Length * 8 + 12)
                {
                    var bright = (color.R * 299 + color.G * 587 + color.B * 114) / 1000 > 150;
                    var text = new TextBlock
                    {
                        Text = label, FontSize = 14, IsHitTestVisible = false,
                        Foreground = new SolidColorBrush(bright ? Colors.Black : Colors.White)
                    };
                    Canvas.SetLeft(text, item.X0 + 8);
                    Canvas.SetTop(text, 17);
                    Tape.Children.Add(text);
                }
            }

            Tape.Width = _tapeLength;
            Tape.RenderTransform = _shift;
        }

        private void ApplyShift()
        {
            _shift.X = TapeWidth / 2 - _pos;
        }

        private TapeItem ItemAtX(double x)
        {
            for (var i = 0; i < _tape.Count; i++)
            {
                if (x < _tape[i].X0 + _tape[i].Width) return _tape[i];
            }

            return _tape[_tape.Count - 1];
        }

        private double XOfTime(DateTime t)
        {
            foreach (var item in _tape)
            {
                if (t < item.Start) return item.X0;
                if (t <= item.End) return item.X0 + (t - item.Start).TotalSeconds / Math.Max(1, (item.End - item.Start).TotalSeconds) * item.Width;
            }

            return _tapeLength;
        }

        private DateTime TimeOfX(double x)
        {
            var item = ItemAtX(x);
            var f = Math.Max(0, Math.Min(1, (x - item.X0) / Math.Max(1, item.Width)));
            return item.Start.AddSeconds(f * (item.End - item.Start).TotalSeconds);
        }

        // ---- scrubbing ----

        private void Tape_Started(object sender, ManipulationStartedEventArgs e)
        {
            StopPlaying();
        }

        private void Tape_Delta(object sender, ManipulationDeltaEventArgs e)
        {
            if (_tape.Count == 0) return;
            SetPos(_pos - e.DeltaManipulation.Translation.X, false);
            e.Handled = true;
        }

        /// <summary>Moves the play head; refreshes the dot on the map, the graph cursor and the info under the tape.</summary>
        private void SetPos(double pos, bool followMap)
        {
            if (_tape.Count == 0) return;
            _pos = Math.Max(0, Math.Min(_tapeLength, pos));
            ApplyShift();

            var item = ItemAtX(_pos);
            if (!ReferenceEquals(item, _current))
            {
                if (_current != null) { _current.Rect.StrokeThickness = 0; _current.Rect.Opacity = 0.75; }
                _current = item;
                item.Rect.StrokeThickness = 2;
                item.Rect.Opacity = 1;
                _selected = item.Section;
                UpdateInfoSection();
                UpdateGraphBand();
            }

            var t = TimeOfX(_pos);
            if (_passedOnly) _trailDirty = true;
            var i0 = IndexAt(t);
            var i1 = Math.Min(_pts.Count - 1, i0 + 1);
            var a = _pts[i0];
            var b = _pts[i1];
            var span = (b.UtcTimestamp - a.UtcTimestamp).TotalSeconds;
            var f = span > 0 && span <= 30 ? Math.Max(0, Math.Min(1, (t - a.UtcTimestamp).TotalSeconds / span)) : 0;
            var lat = a.Latitude + (b.Latitude - a.Latitude) * f;
            var lon = a.Longitude + (b.Longitude - a.Longitude) * f;

            // speed and course from a few points around (the Lumia records no speed or course)
            var ia = Math.Max(0, i0 - 2);
            var ib = Math.Min(_pts.Count - 1, i0 + 3);
            var dt = (_pts[ib].UtcTimestamp - _pts[ia].UtcTimestamp).TotalSeconds;
            double speed = 0, course = -1;
            if (dt > 0 && dt <= 20)
            {
                var cos = Math.Cos(lat * Math.PI / 180);
                var dy = (_pts[ib].Latitude - _pts[ia].Latitude) * 111320.0;
                var dx = (_pts[ib].Longitude - _pts[ia].Longitude) * 111320.0 * cos;
                var dist = Math.Sqrt(dx * dx + dy * dy);
                speed = dist / dt;
                if (dist > 3) course = (Math.Atan2(dx, dy) * 180 / Math.PI + 360) % 360;
            }

            try { Map.UpdatePosition(lat, lon, 1, speed, course, null); } catch { }
            FollowPlayHead(lat, lon);

            var local = t.AddMinutes(a.TimezoneOffsetMinutes);
            var alt = a.Altitude.HasValue ? " · " + a.Altitude.Value.ToString("0", Cs) + " m" : string.Empty;
            InfoNow.Text = local.ToString("H:mm:ss", Cs) + " · " + (speed * 3.6).ToString("0", Cs) + " km/h" + alt;

            if (_graphCursor != null)
            {
                var total = Math.Max(1, (_t1 - _t0).TotalSeconds);
                Canvas.SetLeft(_graphCursor, Math.Max(0, (t - _t0).TotalSeconds / total * ContentWidth - 1));
            }
        }

        private bool _followOn;

        /// <summary>
        /// The map follows the dot with the control's own "follow position" mode (it slides the view smoothly). Calling CenterOn for every step is a jump:
        /// it drops the loaded terrain and loads it again from the coarsest level, which flickered. CenterOn is used once, to switch following on
        /// (again after the user pans the map by hand, which switches it off).
        /// </summary>
        private void FollowPlayHead(double lat, double lon)
        {
            _lastLat = lat;
            _lastLon = lon;
            if (_followOn || !_autoFollow) return;
            _followOn = true;
            var h = LayoutRoot.ActualHeight;
            if (h > 100) Map.FollowAnchorFraction = Math.Max(0.1, Math.Min(0.9, (h - Panel.ActualHeight) / 2 / h));
            Map.CenterOn(lat, lon, Math.Max(15, Map.Zoom));
            Map.FollowPosition = true;
        }

        private void UpdateInfoSection()
        {
            var s = _selected;
            if (s == null)
            {
                InfoTitle.Text = _item != null ? _item.ModeText : string.Empty;
                InfoStats.Text = string.Empty;
                return;
            }

            var title = _titles[s];
            if (s.RunNames != null && s.RunNames.Count > 0) title += " · " + string.Join(" › ", s.RunNames.ToArray());
            InfoTitle.Text = title;
            InfoStats.Text = Describe(s, false);
        }

        // ---- playback: runs play at PlaySpeed x real time, everything between them is skipped quickly ----

        private void Play_Click(object sender, RoutedEventArgs e)
        {
            if (_playing) { StopPlaying(); return; }
            if (_tape.Count == 0) return;
            if (_pos >= _tapeLength - 1) SetPos(0, true);
            _playing = true;
            PlayIcon.Visibility = Visibility.Collapsed;
            PauseIcon.Visibility = Visibility.Visible;
            if (_timer == null)
            {
                _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
                _timer.Tick += Timer_Tick;
            }

            _clock = Stopwatch.StartNew();
            _timer.Start();
        }

        private void Speed_Click(object sender, RoutedEventArgs e)
        {
            int level;
            var b = sender as Button;
            if (b != null && int.TryParse((string)b.Tag, out level)) _speedLevel = Math.Max(0, Math.Min(2, level - 1));
            UpdateSpeedButtons();
        }

        private void UpdateSpeedButtons()
        {
            var buttons = new[] { Speed1, Speed2, Speed3 };
            for (var i = 0; i < buttons.Length; i++)
            {
                buttons[i].Background = (Brush)Application.Current.Resources[i == _speedLevel ? "PhoneAccentBrush" : "GstChromeBrush"];
            }
        }

        private void Follow_Click(object sender, RoutedEventArgs e)
        {
            _autoFollow = !_autoFollow;
            FollowButton.Background = (Brush)Application.Current.Resources[_autoFollow ? "PhoneAccentBrush" : "GstChromeBrush"];
            _followOn = false;
            if (_autoFollow) FollowPlayHead(_lastLat, _lastLon);
            else Map.FollowPosition = false;   // the dot is still updated, the view stays where it is
        }

        private void StopPlaying()
        {
            if (_timer != null) _timer.Stop();
            _playing = false;
            PlayIcon.Visibility = Visibility.Visible;
            PauseIcon.Visibility = Visibility.Collapsed;
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            var dt = _clock.Elapsed.TotalSeconds;
            _clock.Restart();
            if (dt > 0.25) dt = 0.25;
            var item = ItemAtX(_pos);
            var duration = Math.Max(1, (item.End - item.Start).TotalSeconds);
            var pxPerRealSecond = item.Width / duration;
            var skip = item.Section != null && (item.Section.Kind == SkiSectionKind.Rest || item.Section.Kind == SkiSectionKind.NoData);
            var isRun = item.Section == null || item.Section.Type == SkiSectionType.Downhill;
            var speed = skip ? 0 : (isRun ? RunSpeeds : OtherSpeeds)[_speedLevel];
            var step = speed > 0 ? pxPerRealSecond * speed * dt : 500 * dt;
            var next = _pos + step;
            SetPos(next, true);
            if (next >= _tapeLength) StopPlaying();
        }

        // ---- altitude graph ----

        private void DrawGraph()
        {
            Graph.Children.Clear();
            _graphBand = null;
            _graphCursor = null;
            var alt = _pts.Where(p => p.Altitude.HasValue).ToList();
            if (alt.Count < 2) { GraphMin.Text = GraphMax.Text = string.Empty; return; }
            var w = ContentWidth;
            const double h = 120;
            var min = alt.Min(p => p.Altitude.Value); var max = alt.Max(p => p.Altitude.Value);
            var range = Math.Max(10, max - min);
            var total = Math.Max(1, (_t1 - _t0).TotalSeconds);

            _graphBand = new Rectangle { Height = h, Width = 0, Fill = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)) };
            Graph.Children.Add(_graphBand);

            var line = new Polyline { Stroke = new SolidColorBrush(Colors.White), StrokeThickness = 2 };
            var step = Math.Max(1, alt.Count / 300);
            for (var i = 0; i < alt.Count; i += step)
            {
                var p = alt[i];
                var x = (p.UtcTimestamp - _t0).TotalSeconds / total * w;
                var y = h - 8 - (p.Altitude.Value - min) / range * (h - 16);
                line.Points.Add(new Point(x, y));
            }
            Graph.Children.Add(line);
            _graphCursor = new Rectangle { Height = h, Width = 2, Fill = new SolidColorBrush(Color.FromArgb(255, 237, 69, 69)) };
            Graph.Children.Add(_graphCursor);
            GraphMin.Text = min.ToString("0", Cs) + " m";
            GraphMax.Text = max.ToString("0", Cs) + " m";
        }

        private void UpdateGraphBand()
        {
            if (_graphBand == null) return;
            if (_selected == null) { _graphBand.Width = 0; return; }
            var w = ContentWidth;
            var total = Math.Max(1, (_t1 - _t0).TotalSeconds);
            var x = (_selected.StartUtc - _t0).TotalSeconds / total * w;
            Canvas.SetLeft(_graphBand, Math.Max(0, x));
            _graphBand.Width = Math.Max(3, (_selected.EndUtc - _selected.StartUtc).TotalSeconds / total * w);
        }

        // ---- runs ----

        private void BuildRuns()
        {
            RunsPanel.Children.Clear();
            _rows.Clear();
            foreach (var s in _sections.Where(x => x.Type == SkiSectionType.Downhill || x.Type == SkiSectionType.Uphill || x.Kind == SkiSectionKind.LiftQueue || x.Kind == SkiSectionKind.NoData))
            {
                var section = s;
                var bar = new Border { Width = 6, Background = new SolidColorBrush(SectionColor(s)), Margin = new Thickness(0, 0, 12, 0) };
                var title = new TextBlock { Text = _titles[s], FontSize = 19, Foreground = (Brush)Application.Current.Resources["GstTextBrush"] };
                var summary = new TextBlock { Text = Describe(s, false), FontSize = 15, Foreground = (Brush)Application.Current.Resources["GstSubtleBrush"], TextWrapping = TextWrapping.Wrap };
                var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 6, 0, 6) };
                texts.Children.Add(title);
                texts.Children.Add(summary);
                if (s.RunNames != null && s.RunNames.Count > 0)
                {
                    texts.Children.Add(new TextBlock
                    {
                        Text = string.Join(" › ", s.RunNames.ToArray()), FontSize = 14, TextWrapping = TextWrapping.Wrap,
                        Foreground = (Brush)Application.Current.Resources["GstSubtleBrush"]
                    });
                }
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(texts, 1);
                grid.Children.Add(bar);
                grid.Children.Add(texts);
                var row = new Border
                {
                    Child = grid, MinHeight = 66, Margin = new Thickness(0, 0, 0, 4),
                    Background = (Brush)Application.Current.Resources["GstSurfaceBrush"]
                };
                row.MouseLeftButtonUp += (a, b) => Select(section, true);
                RunsPanel.Children.Add(row);
                _rows[s] = row;
            }
        }

        private string Describe(SkiSection s, bool withTitle)
        {
            var d = s.Duration;
            var parts = new List<string>();
            if (withTitle) parts.Add(_titles[s]);
            parts.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1:00}", (int)d.TotalMinutes, d.Seconds));
            parts.Add(s.DistanceMeters >= 1000 ? (s.DistanceMeters / 1000.0).ToString("0.0", Cs) + " km" : s.DistanceMeters.ToString("0", Cs) + " m");
            if (s.Type == SkiSectionType.Downhill || s.Type == SkiSectionType.Uphill)
            {
                parts.Add(s.EffectiveVerticalMeters.ToString("0", Cs) + (s.Type == SkiSectionType.Downhill ? " m ↓" : " m ↑"));
            }
            if (s.Type == SkiSectionType.Downhill)
            {
                var maxSpeed = s.MaxSpeedMetersPerSecond > 0 ? s.MaxSpeedMetersPerSecond : SamplesOf(s).Where(p => p.SpeedMetersPerSecond.HasValue && p.SpeedMetersPerSecond.Value < 100)
                    .Select(p => p.SpeedMetersPerSecond.Value).DefaultIfEmpty(0).Max();
                parts.Add("max " + (maxSpeed * 3.6).ToString("0", Cs) + " km/h");
            }
            return string.Join(" · ", parts);
        }

        /// <summary>A tap in the list of runs: the play head jumps to the middle of that section and the panel gets small so the map shows it.</summary>
        private void Select(SkiSection s, bool fromList)
        {
            StopPlaying();
            var item = _tape.FirstOrDefault(t => ReferenceEquals(t.Section, s));
            if (item != null) SetPos(item.X0 + item.Width / 2, true);
            foreach (var r in _rows)
            {
                r.Value.Background = (Brush)Application.Current.Resources[r.Key == s ? "GstButtonBrush" : "GstSurfaceBrush"];
            }
            if (fromList) SetPanelLarge(false);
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
            var anim = new System.Windows.Media.Animation.DoubleAnimation { To = large ? PanelLargeHeight : PanelSmallHeight, Duration = TimeSpan.FromMilliseconds(200) };
            System.Windows.Media.Animation.Storyboard.SetTarget(anim, Panel);
            System.Windows.Media.Animation.Storyboard.SetTargetProperty(anim, new PropertyPath("Height"));
            var sb = new System.Windows.Media.Animation.Storyboard();
            sb.Children.Add(anim);
            sb.Begin();
        }
    }
}
