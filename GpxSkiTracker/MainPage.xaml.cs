using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GpxSkiTracker.Accel;
using GpxSkiTracker.Analysis.Models;
using Microsoft.Phone.Controls;
using TobikSoft.WPControls;
using GpxSkiTracker.ViewModels;

namespace GpxSkiTracker
{
    public partial class MainPage : PhoneApplicationPage
    {
        private TobikSoft.WPControls.TileMapControl sectionsMapControl;
        // Constructor
        public MainPage()
        {
            InitializeComponent();

            DataContext = App.ViewModel;
            EnsureSectionsMapCreated();
            if (App.ViewModel != null)
            {
                App.ViewModel.AccelerometerStateChanged += () => Deployment.Current.Dispatcher.BeginInvoke(UpdateAccelGraph);
                App.ViewModel.AnalysisUpdated += () =>
                {
                    Deployment.Current.Dispatcher.BeginInvoke(() =>
                    {
                        var selected = MainPanorama.SelectedItem as PanoramaItem;
                        var header = selected != null && selected.Header != null ? selected.Header.ToString() : string.Empty;
                        if (header.Equals("mapa", StringComparison.OrdinalIgnoreCase))
                        {
                            RenderAllSectionsOnMap();
                        }
                        else
                        {
                            RenderSelectedSectionOnMap();
                        }
                    });
                };
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            if (!App.ViewModel.IsDataLoaded)
            {
                App.ViewModel.LoadData();
            }

            App.ViewModel.LoadArchivedTracks();
            UpdateAccelGraph();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            if (accelGraphTimer != null)
            {
                accelGraphTimer.Stop();
            }

            base.OnNavigatedFrom(e);
        }

        private const int GraphWidth = 400;
        private const int GraphHeight = 140;
        private const int GraphWindowMs = 120000;
        private const int GraphRedrawMs = 1000;

        private WriteableBitmap accelGraphBitmap;
        private DispatcherTimer accelGraphTimer;
        private DateTime accelGraphRenderedUtc;

        private void AccelGraphHost_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            AccelGraphHost.Clip = new RectangleGeometry { Rect = new Rect(0, 0, e.NewSize.Width, e.NewSize.Height) };
        }

        // Shows the debug graph while it is enabled in the settings and the accelerometer runs; otherwise hides it and
        // stops the timer. Curves are redrawn once a second and slid left in between so they move smoothly.
        private void UpdateAccelGraph()
        {
            if (!AccelSettingsStore.LoadDebugGraph() || !App.ViewModel.IsAccelerometerRunning)
            {
                AccelGraphPanel.Visibility = Visibility.Collapsed;
                if (accelGraphTimer != null)
                {
                    accelGraphTimer.Stop();
                }

                return;
            }

            if (accelGraphBitmap == null)
            {
                accelGraphBitmap = new WriteableBitmap(GraphWidth, GraphHeight);
                AccelGraphImage.Source = accelGraphBitmap;
                accelGraphTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
                accelGraphTimer.Tick += AccelGraphTimer_Tick;
            }

            AccelGraphPanel.Visibility = Visibility.Visible;
            accelGraphRenderedUtc = DateTime.MinValue;
            accelGraphTimer.Start();
            AccelGraphTimer_Tick(null, EventArgs.Empty);
        }

        private void AccelGraphTimer_Tick(object sender, EventArgs e)
        {
            var now = DateTime.UtcNow;
            if ((now - accelGraphRenderedUtc).TotalMilliseconds >= GraphRedrawMs)
            {
                var buffer = App.ViewModel.AccelGraph;
                if (buffer != null)
                {
                    var scale = buffer.Render(accelGraphBitmap.Pixels, GraphWidth, GraphHeight, now.Ticks / TimeSpan.TicksPerMillisecond, GraphWindowMs);
                    accelGraphBitmap.Invalidate();
                    AccelGraphScaleText.Text = string.Format(CultureInfo.CurrentCulture, "{0:0.00} … {1:0.00} g, 120 s", scale.Min, scale.Max);
                }

                accelGraphRenderedUtc = now;
            }

            AccelGraphShift.X = -(now - accelGraphRenderedUtc).TotalMilliseconds * AccelGraphHost.ActualWidth / GraphWindowMs;
        }

        private async void ArchivedTracks_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var list = sender as LongListSelector;
            var selectedTrack = list != null ? list.SelectedItem as ArchivedTrackItem : null;
            if (selectedTrack == null)
            {
                return;
            }

            list.SelectedItem = null;
            if (selectedTrack.IsLive)
            {
                await App.ViewModel.AnalyzeCurrentSessionAsync();
            }
            else
            {
                await App.ViewModel.AnalyzeArchivedTrackAsync(selectedTrack);
            }
            RenderSelectedSectionOnMap();
            
            // Scroll to Jízdy panorama item (find by header to avoid generated field dependency). selected item is read only so it cant be used
            var jizdyItem = MainPanorama.Items.OfType<PanoramaItem>().FirstOrDefault(pi => pi.Header != null && pi.Header.ToString().Equals("jízdy", StringComparison.OrdinalIgnoreCase));
            if (jizdyItem != null)
            {


            }
        }

        private ArchivedTrackItem archiveActionsItem;
        private bool archiveExportRunning;

        private void ArchivedTrack_Hold(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var element = sender as FrameworkElement;
            var item = element != null ? element.DataContext as ArchivedTrackItem : null;
            if (item == null || item.IsLive)
            {
                return;
            }

            e.Handled = true;
            archiveActionsItem = item;
            ArchiveActionsTitle.Text = string.IsNullOrWhiteSpace(item.Label) ? item.DateText : item.DateText + " – " + item.Label;
            ArchiveActionsStatus.Text = string.Empty;
            ArchiveExportAccelButton.IsEnabled = !string.IsNullOrWhiteSpace(item.AccelFileName);
            ShowArchiveMenu();
            ArchiveActionsOverlay.Visibility = Visibility.Visible;
        }

        private void ShowArchiveMenu()
        {
            ArchiveLabelPanel.Visibility = Visibility.Collapsed;
            ArchiveMenuPanel.Visibility = Visibility.Visible;
        }

        private void CloseArchiveActions()
        {
            ArchiveActionsOverlay.Visibility = Visibility.Collapsed;
            archiveActionsItem = null;
        }

        protected override void OnBackKeyPress(System.ComponentModel.CancelEventArgs e)
        {
            if (ArchiveActionsOverlay.Visibility == Visibility.Visible)
            {
                e.Cancel = true;
                if (!archiveExportRunning)
                {
                    CloseArchiveActions();
                }

                return;
            }

            base.OnBackKeyPress(e);
        }

        private void ArchiveActionsClose_Click(object sender, RoutedEventArgs e)
        {
            if (!archiveExportRunning)
            {
                CloseArchiveActions();
            }
        }

        private void ArchiveEditLabel_Click(object sender, RoutedEventArgs e)
        {
            if (archiveActionsItem == null)
            {
                return;
            }

            ArchiveActionsStatus.Text = string.Empty;
            ArchiveLabelBox.Text = archiveActionsItem.Label ?? string.Empty;
            ArchiveMenuPanel.Visibility = Visibility.Collapsed;
            ArchiveLabelPanel.Visibility = Visibility.Visible;
            ArchiveLabelBox.Focus();
            ArchiveLabelBox.SelectAll();
        }

        private void ArchiveLabelSave_Click(object sender, RoutedEventArgs e)
        {
            if (archiveActionsItem != null)
            {
                App.ViewModel.SetArchivedTrackLabel(archiveActionsItem, ArchiveLabelBox.Text);
            }

            CloseArchiveActions();
        }

        private void ArchiveExportXml_Click(object sender, RoutedEventArgs e)
        {
            RunArchiveExport(true, false);
        }

        private void ArchiveExportGpx_Click(object sender, RoutedEventArgs e)
        {
            RunArchiveExport(false, true);
        }

        private void ArchiveExportBoth_Click(object sender, RoutedEventArgs e)
        {
            RunArchiveExport(true, true);
        }

        private void ArchiveExportAccel_Click(object sender, RoutedEventArgs e)
        {
            RunArchiveExport(false, false, true);
        }

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            NavigationService.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
        }

        private async void RunArchiveExport(bool exportXml, bool exportGpx, bool exportAccel = false)
        {
            if (archiveActionsItem == null || archiveExportRunning)
            {
                return;
            }

            archiveExportRunning = true;
            ArchiveMenuPanel.IsHitTestVisible = false;
            ArchiveActionsStatus.Text = "Exportuji…";
            try
            {
                ArchiveActionsStatus.Text = await App.ViewModel.ExportArchivedTrackAsync(archiveActionsItem, exportXml, exportGpx, exportAccel);
            }
            finally
            {
                archiveExportRunning = false;
                ArchiveMenuPanel.IsHitTestVisible = true;
            }
        }

        private void MainPanorama_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // Attach shared map to proper container depending on selected panorama item
            var selected = MainPanorama.SelectedItem as PanoramaItem;
            if (selected == null) return;

            var header = selected.Header != null ? selected.Header.ToString() : string.Empty;
            if (selected == MapPanoramaItem || header.Equals("mapa", StringComparison.OrdinalIgnoreCase))
            {
                MoveSectionsMapTo(SectionsMapContainer);
                RenderAllSectionsOnMap();
            }
            else if (header.Equals("jízdy", StringComparison.OrdinalIgnoreCase))
            {
                MoveSectionsMapTo(JizdyMapContainer);
                RenderSelectedSectionOnMap();
            }
        }

        private void SectionsMap_Loaded(object sender, RoutedEventArgs e)
        {
            RenderSelectedSectionOnMap();
        }

        private void EnsureSectionsMapCreated()
        {
            if (sectionsMapControl != null)
            {
                return;
            }

            sectionsMapControl = new TobikSoft.WPControls.TileMapControl { Margin = new Thickness(0) };
            sectionsMapControl.Width = double.NaN;
            sectionsMapControl.Height = double.NaN;

            if (SectionsMapContainer != null)
            {
                SectionsMapContainer.Children.Clear();
                SectionsMapContainer.Children.Add(sectionsMapControl);
            }
        }

        private void MoveSectionsMapTo(Grid container)
        {
            if (sectionsMapControl == null) EnsureSectionsMapCreated();
            if (sectionsMapControl == null || container == null) return;

            var parent = sectionsMapControl.Parent as Panel;
            if (parent != null && parent != container)
            {
                parent.Children.Remove(sectionsMapControl);
            }

            if (!container.Children.Contains(sectionsMapControl))
            {
                container.Children.Clear();
                container.Children.Add(sectionsMapControl);
            }
        }



        private void MapSectionsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selectedItem = MapSectionsList.SelectedItem as ViewModels.AnalysisRideItem;
            App.ViewModel.SelectedMapSection = selectedItem != null ? selectedItem.Section : null;
            RenderSelectedSectionOnMap();
            RefreshMapSectionListHighlight();
        }

        private void MapSectionsList_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshMapSectionListHighlight();
        }

        private void RenderSelectedSectionOnMap()
        {
            EnsureSectionsMapCreated();
            // Highlight the selected section in the list and scroll it into view
            try
            {
                if (MapSectionsList != null)
                {
                    var selectedItem = App.ViewModel.AnalysisRideItems.FirstOrDefault(item => item != null && item.Section == App.ViewModel.SelectedMapSection);
                    MapSectionsList.SelectedItem = selectedItem;
                    if (selectedItem != null)
                    {
                        MapSectionsList.ScrollIntoView(selectedItem);
                    }
                }
            }
            catch { }
            RefreshMapSectionListHighlight();
            if (sectionsMapControl == null)
            {
                return;
            }

            var section = App.ViewModel.SelectedMapSection;
            var allPoints = App.ViewModel.AnalyzedTrackPoints;
            if (section == null || allPoints == null || allPoints.Count == 0)
            {
                EnsureSectionsMapCreated();
                sectionsMapControl.SetTrackData(new List<GpsNode>());
                return;
            }

            var sectionPoints = GetSectionPoints(allPoints, section);
            if (sectionPoints.Count < 2)
            {
                EnsureSectionsMapCreated();
                sectionsMapControl.SetTrackData(new List<GpsNode>());
                return;
            }

            var color = GetSectionColor(section.Type);
            var colorArgb = unchecked((int)(((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B));

            var trackNodes = sectionPoints
                .Select(point => new GpsNode
                {
                    Lat = point.Latitude,
                    Lon = point.Longitude,
                    Importance = 1.0,
                    ColorArgb = colorArgb
                })
                .ToList();

            EnsureSectionsMapCreated();
            sectionsMapControl.SetTrackData(trackNodes);

            var centerLat = sectionPoints.Average(point => point.Latitude);
            var centerLon = sectionPoints.Average(point => point.Longitude);
            sectionsMapControl.CenterOnGps(centerLat, centerLon, EstimateZoom(sectionPoints));
        }

        private void RefreshMapSectionListHighlight()
        {
            if (MapSectionsList == null)
            {
                return;
            }

            var selectedItem = MapSectionsList.SelectedItem;
            for (var i = 0; i < MapSectionsList.Items.Count; i++)
            {
                var container = MapSectionsList.ItemContainerGenerator.ContainerFromIndex(i) as ListBoxItem;
                if (container == null)
                {
                    continue;
                }

                var isSelected = Equals(MapSectionsList.Items[i], selectedItem);
                if (isSelected)
                {
                    container.Background = new SolidColorBrush(Color.FromArgb(70, 0, 120, 215));
                    container.BorderBrush = new SolidColorBrush(Color.FromArgb(255, 0, 120, 215));
                    container.BorderThickness = new Thickness(1);
                }
                else
                {
                    container.Background = new SolidColorBrush(Colors.Transparent);
                    container.BorderBrush = new SolidColorBrush(Colors.Transparent);
                    container.BorderThickness = new Thickness(0);
                }
            }
        }

        private static List<TrackPoint> GetSectionPoints(IList<TrackPoint> points, SkiSection section)
        {
            if (points == null || section == null || points.Count == 0)
            {
                return new List<TrackPoint>();
            }

            var start = Math.Max(0, section.StartPointIndex);
            var end = Math.Min(points.Count - 1, section.EndPointIndex);
            if (end < start)
            {
                end = start;
            }

            return points.Skip(start).Take(end - start + 1).ToList();
        }

        private static Color GetSectionColor(SkiSectionType type)
        {
            switch (type)
            {
                case SkiSectionType.Downhill:
                    return Color.FromArgb(255, 0, 51, 102); // tmavě modrá
                case SkiSectionType.Uphill:
                    return Color.FromArgb(255, 0, 100, 0); // tmavě zelená
                case SkiSectionType.Waiting:
                    return Color.FromArgb(255, 128, 0, 128); // fialová
                case SkiSectionType.Transfer:
                    return Color.FromArgb(255, 128, 0, 128); // fialová (transfer)
                default:
                    return Colors.Red;
            }
        }

        private static double EstimateZoom(IList<TrackPoint> points)
        {
            if (points == null || points.Count < 2)
            {
                return 15;
            }

            var minLat = points.Min(point => point.Latitude);
            var maxLat = points.Max(point => point.Latitude);
            var minLon = points.Min(point => point.Longitude);
            var maxLon = points.Max(point => point.Longitude);

            var diagonalMeters = GeoDetectionDistance(minLat, minLon, maxLat, maxLon);
            if (diagonalMeters > 5000) return 12;
            if (diagonalMeters > 2500) return 13;
            if (diagonalMeters > 1200) return 14;
            if (diagonalMeters > 600) return 15;
            return 16;
        }

        private static double GeoDetectionDistance(double lat1, double lon1, double lat2, double lon2)
        {
            const double earthRadius = 6371000.0;
            var dLat = (lat2 - lat1) * Math.PI / 180.0;
            var dLon = (lon2 - lon1) * Math.PI / 180.0;
            var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                    Math.Cos(lat1 * Math.PI / 180.0) * Math.Cos(lat2 * Math.PI / 180.0) *
                    Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return earthRadius * c;
        }

        private void RenderAllSectionsOnMap()
        {
            EnsureSectionsMapCreated();
            if (sectionsMapControl == null)
            {
                return;
            }

            var allPoints = App.ViewModel.AnalyzedTrackPoints;
            var sections = App.ViewModel.ArchivedTrackAnalysisSections;
            if (allPoints == null || allPoints.Count == 0 || sections == null || sections.Count == 0)
            {
                sectionsMapControl.SetTrackData(new List<GpsNode>());
                return;
            }

            var nodes = new List<GpsNode>();
            for (int si = 0; si < sections.Count; si++)
            {
                var section = sections[si];
                var pts = GetSectionPoints(allPoints, section);
                if (pts == null || pts.Count == 0) continue;
                var color = GetSectionColor(section.Type);
                var colorArgb = unchecked((int)(((uint)color.A << 24) | ((uint)color.R << 16) | ((uint)color.G << 8) | color.B));
                foreach (var p in pts)
                {
                    nodes.Add(new GpsNode { Lat = p.Latitude, Lon = p.Longitude, Importance = 1.0, ColorArgb = colorArgb });
                }
            }

            sectionsMapControl.SetTrackData(nodes);
            var centerLat = allPoints.Average(pt => pt.Latitude);
            var centerLon = allPoints.Average(pt => pt.Longitude);
            sectionsMapControl.CenterOnGps(centerLat, centerLon, EstimateZoom(allPoints));
        }

        private void StartTracking_Click(object sender, RoutedEventArgs e)
        {
            App.ViewModel.StartTracking();
        }

        private void PauseTracking_Click(object sender, RoutedEventArgs e)
        {
            App.ViewModel.PauseTracking();
        }

        private void StopTracking_Click(object sender, RoutedEventArgs e)
        {
            var result = MessageBox.Show("Opravdu chceš uložit a ukončit aktuální nahrávání?", "Ukončit nahrávání", MessageBoxButton.OKCancel);
            if (result != MessageBoxResult.OK)
            {
                return;
            }

            App.ViewModel.StopTrackingAndArchiveCurrentSession();
        }

        private void Warmup_Click(object sender, RoutedEventArgs e)
        {
            App.ViewModel.ToggleWarmup();
        }

        private void RenderAltitudeGraph_Click(object sender, RoutedEventArgs e)
        {
            RenderAltitudeGraph();
        }

        private void RenderAltitudeGraph()
        {
            const int minuteCount = 480; // 08:30 -> 16:30 (kept for semantics)
            const int bucketSeconds = 30; // aggregate every 30 seconds
            const double left = 42;
            const double top = 12;
            const double plotWidth = 480;
            const double plotHeight = 150;

            AltitudeGraphCanvas.Children.Clear();

            var axisBrush = new SolidColorBrush(Colors.Gray);
            var lineBrush = new SolidColorBrush(Colors.Black);
            var textBrush = new SolidColorBrush(Colors.Gray);

            AltitudeGraphCanvas.Width = 540;
            AltitudeGraphCanvas.Height = 220;

            // Axes
            AltitudeGraphCanvas.Children.Add(new Line
            {
                X1 = left,
                Y1 = top + plotHeight,
                X2 = left + plotWidth,
                Y2 = top + plotHeight,
                Stroke = axisBrush,
                StrokeThickness = 1
            });

            AltitudeGraphCanvas.Children.Add(new Line
            {
                X1 = left,
                Y1 = top,
                X2 = left,
                Y2 = top + plotHeight,
                Stroke = axisBrush,
                StrokeThickness = 1
            });

            var graphStart = new DateTime(2000, 1, 1, 8, 30, 0);
            for (var hourIndex = 0; hourIndex <= 8; hourIndex++)
            {
                var minuteOffset = hourIndex * 60;
                // position based on seconds fraction so it adapts to bucketSeconds
                var secondsFromStart = hourIndex * 3600;
                var totalSeconds = minuteCount * 60;
                var x = left + (secondsFromStart / (double)totalSeconds) * plotWidth;
                var tickHeight = 6;

                AltitudeGraphCanvas.Children.Add(new Line
                {
                    X1 = x,
                    Y1 = top + plotHeight,
                    X2 = x,
                    Y2 = top + plotHeight + tickHeight,
                    Stroke = axisBrush,
                    StrokeThickness = 1
                });

                var label = new TextBlock
                {
                    Text = graphStart.AddMinutes(minuteOffset).ToString("HH:mm", CultureInfo.InvariantCulture),
                    Foreground = textBrush,
                    FontSize = 12
                };
                AltitudeGraphCanvas.Children.Add(label);
                Canvas.SetLeft(label, x - 18);
                Canvas.SetTop(label, top + plotHeight + 8);
            }

            var allSamples = App.ViewModel.Samples.ToList();
            if (allSamples.Count == 0)
            {
                AltitudeGraphInfoText.Text = "Žádná data pro graf.";
                return;
            }

            var samplesByMinute = new List<GpsSample>(minuteCount);
            var grouped = allSamples
                .Where(sample => sample != null && sample.Altitude.HasValue)
                .Select(sample => new
                {
                    Sample = sample,
                    LocalTime = sample.UtcTimestamp.AddMinutes(sample.TimezoneOffsetMinutes)
                })
                .ToList();

            if (grouped.Count == 0)
            {
                AltitudeGraphInfoText.Text = "Body nemají výšku.";
                return;
            }

            var graphDateBuckets = grouped[0].LocalTime.Date;
            var dayStartBuckets = graphDateBuckets.AddHours(8).AddMinutes(30);

            for (var minute = 0; minute < minuteCount; minute++)
            {
                var bucketStart = dayStartBuckets.AddMinutes(minute);
                var bucketEnd = bucketStart.AddMinutes(1);

                var bucket = grouped
                    .Where(entry => entry.LocalTime >= bucketStart && entry.LocalTime < bucketEnd)
                    .Select(entry => entry.Sample)
                    .ToList();

                if (bucket.Count == 0)
                {
                    samplesByMinute.Add(null);
                    continue;
                }

                // 1 bod / minuta: vyber nejlepší accuracy
                var chosen = bucket
                    .OrderBy(sample => sample.AccuracyMeters.HasValue ? sample.AccuracyMeters.Value : double.MaxValue)
                    .ThenBy(sample => sample.UtcTimestamp)
                    .First();

                samplesByMinute.Add(chosen);
            }

            var validAltitudes = samplesByMinute.Where(sample => sample != null && sample.Altitude.HasValue).Select(sample => sample.Altitude.Value).ToList();
            if (validAltitudes.Count == 0)
            {
                AltitudeGraphInfoText.Text = "V čase 08:30–16:30 nejsou výšková data.";
                return;
            }

            var minAltitude = validAltitudes.Min();
            var maxAltitude = validAltitudes.Max();
            if (Math.Abs(maxAltitude - minAltitude) < 0.1)
            {
                maxAltitude += 1;
                minAltitude -= 1;
            }

            var altitudeTicks = 4;
            for (var tickIndex = 0; tickIndex <= altitudeTicks; tickIndex++)
            {
                var value = minAltitude + ((maxAltitude - minAltitude) / altitudeTicks) * tickIndex;
                var y = top + plotHeight - ((value - minAltitude) / (maxAltitude - minAltitude)) * plotHeight;

                AltitudeGraphCanvas.Children.Add(new Line
                {
                    X1 = left - 4,
                    Y1 = y,
                    X2 = left,
                    Y2 = y,
                    Stroke = axisBrush,
                    StrokeThickness = 1
                });

                var label = new TextBlock
                {
                    Text = value.ToString("0", CultureInfo.InvariantCulture),
                    Foreground = textBrush,
                    FontSize = 12
                };
                AltitudeGraphCanvas.Children.Add(label);
                Canvas.SetLeft(label, 0);
                Canvas.SetTop(label, y - 10);
            }
            // Draw as polylines with bucketSeconds resolution
            var totalSecondsRange = minuteCount * 60;
            var sampleCount = totalSecondsRange / bucketSeconds;

            var samplesByBucket = new List<GpsSample>(sampleCount);
            var graphDate = grouped[0].LocalTime.Date;
            var dayStart = graphDate.AddHours(8).AddMinutes(30);

            for (var bucket = 0; bucket < sampleCount; bucket++)
            {
                var bucketStart = dayStartBuckets.AddSeconds(bucket * bucketSeconds);
                var bucketEnd = bucketStart.AddSeconds(bucketSeconds);

                var bucketItems = grouped
                    .Where(entry => entry.LocalTime >= bucketStart && entry.LocalTime < bucketEnd)
                    .Select(entry => entry.Sample)
                    .ToList();

                if (bucketItems.Count == 0)
                {
                    samplesByBucket.Add(null);
                    continue;
                }

                var chosen = bucketItems
                    .OrderBy(sample => sample.AccuracyMeters.HasValue ? sample.AccuracyMeters.Value : double.MaxValue)
                    .ThenBy(sample => sample.UtcTimestamp)
                    .First();

                samplesByBucket.Add(chosen);
            }

            // create polyline segments (break on gaps)
            var currentPoints = new System.Windows.Media.PointCollection();
            for (var b = 0; b < samplesByBucket.Count; b++)
            {
                var sample = samplesByBucket[b];
                if (sample == null || !sample.Altitude.HasValue)
                {
                    if (currentPoints.Count >= 2)
                    {
                        var poly = new Polyline { Stroke = lineBrush, StrokeThickness = 1, Points = currentPoints };
                        AltitudeGraphCanvas.Children.Add(poly);
                    }
                    currentPoints = new System.Windows.Media.PointCollection();
                    continue;
                }

                var secondsFromStart = b * bucketSeconds;
                var x = left + (secondsFromStart / (double)totalSecondsRange) * plotWidth;
                var y = top + ((maxAltitude - sample.Altitude.Value) / (maxAltitude - minAltitude)) * plotHeight;

                currentPoints.Add(new System.Windows.Point(x, y));
            }

            if (currentPoints.Count >= 2)
            {
                var poly = new Polyline { Stroke = lineBrush, StrokeThickness = 1, Points = currentPoints };
                AltitudeGraphCanvas.Children.Add(poly);
            }

            var countWithData = samplesByBucket.Count(s => s != null && s.Altitude.HasValue);
            AltitudeGraphInfoText.Text = string.Format(
                CultureInfo.InvariantCulture,
                "Vykresleno: {0} 30s-bodů | min: {1:0} m | max: {2:0} m",
                countWithData,
                minAltitude,
                maxAltitude);
        }

    }
}
