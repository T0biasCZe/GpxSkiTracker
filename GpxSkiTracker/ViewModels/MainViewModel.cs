using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Device.Location;
using System.Globalization;
using System.IO;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Media.Imaging;
using System.Diagnostics;
using System.Reflection;
using System.Xml;
using System.Xml.Serialization;
using GpxSkiTracker.Accel;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.ResortMetadata.Models;
using GpxSkiTracker.Analysis.Services;
using Microsoft.Phone.Info;
using Microsoft.Phone.Shell;
using GpxSkiTracker.Resources;
using Windows.Phone.Devices.Power;

namespace GpxSkiTracker.ViewModels
{
    public class MainViewModel : INotifyPropertyChanged
    {
        // 0 means show full data; >0 means show only up to N minutes from session start
        public int DisplayEndMinutes { get; set; } = 0;

        private const string SessionStateFileName = "gps-session.xml";
        private const string ArchiveIndexFileName = "gpx-archive-index.xml";
        private const string ArchivedFilePrefix = "track_";
        private const string ArchivedSessionExtension = ".xml";
        private const string BackupSuffix = "-backup";
        private const string ExportFolderName = "GpxSkiTracker";
        private static readonly TimeSpan ForcedSampleInterval = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan WarmupPollInterval = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan MinSampleGap = TimeSpan.FromMilliseconds(900);
        private const double MinDistanceMeters = 1.0;

        private readonly DispatcherTimer autoSaveTimer;
        private readonly DispatcherTimer forcedSampleTimer;
        private readonly DispatcherTimer warmupTimer;
        private readonly DispatcherTimer powerMonitorTimer;
        private readonly Dispatcher dispatcher;
        private readonly SkiRunAnalyzer skiRunAnalyzer;
        private readonly Dictionary<string, BitmapImage> embeddedIconCache = new Dictionary<string, BitmapImage>();
        private ResortDefinition loadedResort;
        private GeoCoordinateWatcher watcher;
        private GeoCoordinateWatcher warmupWatcher;
        private Windows.Devices.Sensors.Accelerometer accelerometer;
        private Windows.Devices.Sensors.Compass compass;
        private AccelerometerRecorder accelRecorder;
        private bool isTrackingStarted;
        private bool isWarmupActive;
        private DateTime lastPersistUtc = DateTime.MinValue;
        private DateTime lastSampleRecordedUtc = DateTime.MinValue;
        private int currentSessionStartIndex;
        private TrackingSessionStatus trackingStatus = TrackingSessionStatus.Stopped;
        private string currentTrackColorHex = "#ff0000";
        private DispatcherTimer liveAutoAnalysisTimer;
        private const int LiveAutoAnalysisIntervalSeconds = 60;
        private const int PowerMonitorIntervalSeconds = 10;
        private static readonly TimeSpan ForegroundAnalysisStaleThreshold = TimeSpan.FromMinutes(2);

        // Adaptive incremental analysis parameters
        private const int MinIncrementalHistoryMinutes = 5;
        private const int MaxIncrementalHistoryMinutes = 90;
        private const int OverlapSecondsDefault = 10;
        private const int PauseGapThresholdSeconds = 30;
        private const int UphillTrendLookbackSeconds = 60;
        private const double UphillVerticalSpeedThresholdMetersPerSecond = 0.5;
        private const int MinUphillMergeFragmentSeconds = 15;

        public MainViewModel()
        {
            dispatcher = Deployment.Current.Dispatcher;
            Samples = new ObservableCollection<GpsSample>();
            BatteryReadings = new List<BatteryReading>();
            ArchivedTracks = new ObservableCollection<ArchivedTrackItem>();
            autoSaveTimer = new DispatcherTimer();
            autoSaveTimer.Interval = TimeSpan.FromMinutes(1);
            autoSaveTimer.Tick += AutoSaveTimer_Tick;

            forcedSampleTimer = new DispatcherTimer();
            forcedSampleTimer.Interval = ForcedSampleInterval;
            forcedSampleTimer.Tick += ForcedSampleTimer_Tick;

            warmupTimer = new DispatcherTimer();
            warmupTimer.Interval = WarmupPollInterval;
            warmupTimer.Tick += WarmupTimer_Tick;

            powerMonitorTimer = new DispatcherTimer();
            powerMonitorTimer.Interval = TimeSpan.FromSeconds(PowerMonitorIntervalSeconds);
            powerMonitorTimer.Tick += PowerMonitorTimer_Tick;

            skiRunAnalyzer = new SkiRunAnalyzer();

            CurrentLatitudeText = "-";
            CurrentLongitudeText = "-";
            CurrentAltitudeText = "-";
            CurrentAccuracyText = "-";
            SampleCountText = "0";
            LastSampleUtcText = "-";
            LastSampleTimezoneMinutesText = "-";
            WarmupStatusText = "Warmup vypnuto.";

            LoadState();
            LoadArchivedTracks();

            ArchivedTrackAnalysisSections = new ObservableCollection<SkiSection>();
            AnalysisRideItems = new ObservableCollection<AnalysisRideItem>();
            ArchivedTrackAnalysisStatusText = "Vyber archivn� z�znam pro anal�zu.";
            ArchivedTrackAnalysisSummaryText = string.Empty;
            ArchivedTrackAnalysisProgressText = string.Empty;
            ArchivedTrackAnalysisProgressValue = 0;
            ArchivedTrackAnalysisProgressVisibility = Visibility.Collapsed;
            AnalysisResultVisibility = Visibility.Collapsed;
            UpRideCountText = "0";
            DownRideCountText = "0";
            UpRideTimeText = "00:00:00";
            DownRideTimeText = "00:00:00";
            WaitingTimeText = "00:00:00";
            LiftTimeText = "00:00:00";
            AnalyzedTrackPoints = new List<TrackPoint>();
            SelectedMapSection = null;
            SelectedMapSectionRangeText = "Vyber sekci pro mapu.";
            
        }

        public ObservableCollection<GpsSample> Samples { get; private set; }
        public List<BatteryReading> BatteryReadings { get; private set; }
        public ObservableCollection<ArchivedTrackItem> ArchivedTracks { get; private set; }
        public ObservableCollection<SkiSection> ArchivedTrackAnalysisSections { get; private set; }
        public ObservableCollection<AnalysisRideItem> AnalysisRideItems { get; private set; }

        private IList<TrackPoint> analyzedTrackPoints;
        public IList<TrackPoint> AnalyzedTrackPoints
        {
            get { return analyzedTrackPoints; }
            private set { SetField(ref analyzedTrackPoints, value, "AnalyzedTrackPoints"); }
        }

        private string lastAnalysisTimeText;
        public string LastAnalysisTimeText
        {
            get { return lastAnalysisTimeText; }
            private set { SetField(ref lastAnalysisTimeText, value, "LastAnalysisTimeText"); }
        }

        private SkiSection selectedMapSection;
        public SkiSection SelectedMapSection
        {
            get { return selectedMapSection; }
            set
            {
                if (SetField(ref selectedMapSection, value, "SelectedMapSection"))
                {
                    var section = selectedMapSection;
                    if (section == null)
                    {
                        SelectedMapSectionRangeText = "Vyber sekci pro mapu.";
                    }
                    else
                    {
                        SelectedMapSectionRangeText = string.Format(
                            CultureInfo.InvariantCulture,
                            "{0:yyyy-MM-dd HH:mm:ss} UTC � {1:yyyy-MM-dd HH:mm:ss} UTC",
                            section.StartUtc,
                            section.EndUtc);
                    }
                }
            }
        }

        private string selectedMapSectionRangeText;
        public string SelectedMapSectionRangeText
        {
            get { return selectedMapSectionRangeText; }
            private set { SetField(ref selectedMapSectionRangeText, value, "SelectedMapSectionRangeText"); }
        }

        private string currentLatitudeText;
        public string CurrentLatitudeText
        {
            get { return currentLatitudeText; }
            private set { SetField(ref currentLatitudeText, value, "CurrentLatitudeText"); }
        }

        private string currentLongitudeText;
        public string CurrentLongitudeText
        {
            get { return currentLongitudeText; }
            private set { SetField(ref currentLongitudeText, value, "CurrentLongitudeText"); }
        }

        private string currentAltitudeText;
        public string CurrentAltitudeText
        {
            get { return currentAltitudeText; }
            private set { SetField(ref currentAltitudeText, value, "CurrentAltitudeText"); }
        }

        private string currentAccuracyText;
        public string CurrentAccuracyText
        {
            get { return currentAccuracyText; }
            private set { SetField(ref currentAccuracyText, value, "CurrentAccuracyText"); }
        }

        private string sampleCountText;
        public string SampleCountText
        {
            get { return sampleCountText; }
            private set { SetField(ref sampleCountText, value, "SampleCountText"); }
        }

        private string lastSampleUtcText;
        public string LastSampleUtcText
        {
            get { return lastSampleUtcText; }
            private set { SetField(ref lastSampleUtcText, value, "LastSampleUtcText"); }
        }

        private string lastSampleTimezoneMinutesText;
        public string LastSampleTimezoneMinutesText
        {
            get { return lastSampleTimezoneMinutesText; }
            private set { SetField(ref lastSampleTimezoneMinutesText, value, "LastSampleTimezoneMinutesText"); }
        }

        private bool isAnalyzingArchivedTrack;
        public bool IsAnalyzingArchivedTrack
        {
            get { return isAnalyzingArchivedTrack; }
            private set { SetField(ref isAnalyzingArchivedTrack, value, "IsAnalyzingArchivedTrack"); }
        }

        private string archivedTrackAnalysisStatusText;
        public string ArchivedTrackAnalysisStatusText
        {
            get { return archivedTrackAnalysisStatusText; }
            private set { SetField(ref archivedTrackAnalysisStatusText, value, "ArchivedTrackAnalysisStatusText"); }
        }

        private string archivedTrackAnalysisSummaryText;
        public string ArchivedTrackAnalysisSummaryText
        {
            get { return archivedTrackAnalysisSummaryText; }
            private set { SetField(ref archivedTrackAnalysisSummaryText, value, "ArchivedTrackAnalysisSummaryText"); }
        }

        private string archivedTrackAnalysisProgressText;
        public string ArchivedTrackAnalysisProgressText
        {
            get { return archivedTrackAnalysisProgressText; }
            private set { SetField(ref archivedTrackAnalysisProgressText, value, "ArchivedTrackAnalysisProgressText"); }
        }

        private Visibility archivedTrackAnalysisProgressVisibility;
        public Visibility ArchivedTrackAnalysisProgressVisibility
        {
            get { return archivedTrackAnalysisProgressVisibility; }
            private set { SetField(ref archivedTrackAnalysisProgressVisibility, value, "ArchivedTrackAnalysisProgressVisibility"); }
        }

        private double archivedTrackAnalysisProgressValue;
        public double ArchivedTrackAnalysisProgressValue
        {
            get { return archivedTrackAnalysisProgressValue; }
            private set { SetField(ref archivedTrackAnalysisProgressValue, value, "ArchivedTrackAnalysisProgressValue"); }
        }

        private Visibility analysisResultVisibility;
        public Visibility AnalysisResultVisibility
        {
            get { return analysisResultVisibility; }
            private set { SetField(ref analysisResultVisibility, value, "AnalysisResultVisibility"); }
        }

        private DateTime lastFullAnalysisUtc = DateTime.MinValue;
        private bool foregroundAnalysisRefreshRequested;

        private string upRideCountText;
        public string UpRideCountText
        {
            get { return upRideCountText; }
            private set { SetField(ref upRideCountText, value, "UpRideCountText"); }
        }

        private string downRideCountText;
        public string DownRideCountText
        {
            get { return downRideCountText; }
            private set { SetField(ref downRideCountText, value, "DownRideCountText"); }
        }

        private string upRideTimeText;
        public string UpRideTimeText
        {
            get { return upRideTimeText; }
            private set { SetField(ref upRideTimeText, value, "UpRideTimeText"); }
        }

        private string downRideTimeText;
        public string DownRideTimeText
        {
            get { return downRideTimeText; }
            private set { SetField(ref downRideTimeText, value, "DownRideTimeText"); }
        }

        private string waitingTimeText;
        public string WaitingTimeText
        {
            get { return waitingTimeText; }
            private set { SetField(ref waitingTimeText, value, "WaitingTimeText"); }
        }

        private string liftTimeText;
        public string LiftTimeText
        {
            get { return liftTimeText; }
            private set { SetField(ref liftTimeText, value, "LiftTimeText"); }
        }

        private string sessionDistanceText;
        public string SessionDistanceText
        {
            get { return sessionDistanceText; }
            private set { SetField(ref sessionDistanceText, value, "SessionDistanceText"); }
        }

        private string sessionDurationText;
        public string SessionDurationText
        {
            get { return sessionDurationText; }
            private set { SetField(ref sessionDurationText, value, "SessionDurationText"); }
        }

        private string sessionUphillCountText;
        public string SessionUphillCountText
        {
            get { return sessionUphillCountText; }
            private set { SetField(ref sessionUphillCountText, value, "SessionUphillCountText"); }
        }

        private string sessionDownhillCountText;
        public string SessionDownhillCountText
        {
            get { return sessionDownhillCountText; }
            private set { SetField(ref sessionDownhillCountText, value, "SessionDownhillCountText"); }
        }

        private string _sampleProperty = "Sample Runtime Property Value";
        /// <summary>
        /// Sample ViewModel property; this property is used in the view to display its value using a Binding
        /// </summary>
        /// <returns></returns>
        public string SampleProperty
        {
            get
            {
                return _sampleProperty;
            }
            set
            {
                if (value != _sampleProperty)
                {
                    _sampleProperty = value;
                    NotifyPropertyChanged("SampleProperty");
                }
            }
        }

        /// <summary>
        /// Sample property that returns a localized string
        /// </summary>
        public string LocalizedSampleProperty
        {
            get
            {
                return AppResources.SampleProperty;
            }
        }

        public bool IsDataLoaded
        {
            get;
            private set;
        }

        public TrackingSessionStatus TrackingStatus
        {
            get { return trackingStatus; }
            private set
            {
                if (trackingStatus != value)
                {
                    trackingStatus = value;
                    NotifyPropertyChanged("TrackingStatus");
                    NotifyPropertyChanged("TrackingStatusText");
                    NotifyPropertyChanged("CanStartTracking");
                    NotifyPropertyChanged("CanPauseTracking");
                    NotifyPropertyChanged("CanStopTracking");
                }
            }
        }

        public string TrackingStatusText
        {
            get
            {
                switch (TrackingStatus)
                {
                    case TrackingSessionStatus.Running:
                        return "Running";
                    case TrackingSessionStatus.Paused:
                        return "Paused";
                    default:
                        return "Stopped";
                }
            }
        }

        public bool CanStartTracking
        {
            get { return TrackingStatus != TrackingSessionStatus.Running; }
        }

        public bool CanPauseTracking
        {
            get { return TrackingStatus == TrackingSessionStatus.Running; }
        }

        public bool CanStopTracking
        {
            get { return TrackingStatus != TrackingSessionStatus.Stopped; }
        }

        public string WarmupButtonText
        {
            get { return isWarmupActive ? "Warmup Stop" : "Warmup"; }
        }

        private string warmupStatusText;
        public string WarmupStatusText
        {
            get { return warmupStatusText; }
            private set { SetField(ref warmupStatusText, value, "WarmupStatusText"); }
        }

        public string CurrentTrackColorHex
        {
            get { return currentTrackColorHex; }
            private set
            {
                if (SetField(ref currentTrackColorHex, value, "CurrentTrackColorHex"))
                {
                    SaveState();
                }
            }
        }

        public void LoadData()
        {
            LoadState();

            if (TrackingStatus == TrackingSessionStatus.Running)
            {
                StartTrackingInternal();
            }

            IsDataLoaded = true;
            NotifyPropertyChanged("IsDataLoaded");
        }

        public void StartTracking()
        {
            if (TrackingStatus == TrackingSessionStatus.Running)
            {
                return;
            }

            if (isWarmupActive)
            {
                StopWarmup();
            }

            if (TrackingStatus == TrackingSessionStatus.Stopped && Samples.Count > 0)
            {
                // Keep the existing samples and continue a new recording.
            }

            StartTrackingInternal();
            TrackingStatus = TrackingSessionStatus.Running;
            SaveState();
            
            // Start live auto-analysis AFTER TrackingStatus is set
            StartLiveAutoAnalysis();
            UpdateLiveTile();
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartTracking: live auto-analysis started at {0:O}", DateTime.Now));
        }

        public void PauseTracking()
        {
            if (TrackingStatus != TrackingSessionStatus.Running)
            {
                return;
            }

            StopWatcherAndTimer();
            TrackingStatus = TrackingSessionStatus.Paused;
            SaveState();
        }

        public void StopTracking()
        {
            if (TrackingStatus == TrackingSessionStatus.Stopped)
            {
                SaveState();
                return;
            }

            StopWatcherAndTimer();
            StopPowerMonitor();
            TrackingStatus = TrackingSessionStatus.Stopped;
            ClearLiveTile();
            SaveState();
        }

        public bool StopTrackingAndArchiveCurrentSession()
        {
            if (isTrackingStarted)
            {
                StopWatcherAndTimer();
            }

            if (currentSessionStartIndex < 0)
            {
                currentSessionStartIndex = 0;
            }

            if (currentSessionStartIndex > Samples.Count)
            {
                currentSessionStartIndex = Samples.Count;
            }

            var currentSessionSamples = Samples.Skip(currentSessionStartIndex).ToList();
            var archived = false;
            if (currentSessionSamples.Count > 0)
            {
                var started = currentSessionSamples[0].UtcTimestamp;
                var ended = currentSessionSamples[currentSessionSamples.Count - 1].UtcTimestamp;
                var fileName = ArchivedFilePrefix + started.ToString("yyyy-MM-dd_HH_mm_ss", CultureInfo.InvariantCulture) + ArchivedSessionExtension;

                try
                {
                    ArchiveSessionXml(fileName, started, ended, currentSessionSamples, BatteryReadings.ToList());
                    var accelFileName = ArchiveAccelLog(fileName);
                    AddArchivedTrackItem(fileName, started, ended, currentSessionSamples.Count, currentSessionSamples, accelFileName);
                    archived = true;
                }
                catch
                {
                    archived = false;
                }
            }

            if (!archived)
            {
                // Nothing was archived, so the accelerometer log of this recording has no owner.
                DeleteCurrentAccelLog();
            }

            StopPowerMonitor();

            Samples.Clear();
            BatteryReadings.Clear();
            currentSessionStartIndex = 0;
            lastSampleRecordedUtc = DateTime.MinValue;
            TrackingStatus = TrackingSessionStatus.Stopped;
            UpdateEmptyDisplay();
            ClearLiveTile();
            SaveState();
            NotifySampleCountChanged();
            return archived;
        }

        public void ToggleTracking()
        {
            if (TrackingStatus == TrackingSessionStatus.Running)
            {
                PauseTracking();
            }
            else
            {
                StartTracking();
            }
        }

        public void ToggleWarmup()
        {
            if (isWarmupActive)
            {
                StopWarmup();
            }
            else
            {
                StartWarmup();
            }
        }

        public void StartWarmup()
        {
            if (TrackingStatus == TrackingSessionStatus.Running)
            {
                WarmupStatusText = "Warmup nelze zapnout b�hem aktivn�ho z�znamu.";
                return;
            }

            if (isWarmupActive)
            {
                return;
            }

            warmupWatcher = new GeoCoordinateWatcher(GeoPositionAccuracy.High)
            {
                MovementThreshold = 0
            };

            warmupWatcher.Start();
            warmupTimer.Start();
            isWarmupActive = true;
            WarmupStatusText = "Warmup b�� (polling ka�d�ch 5 s, body se neukl�daj�).";
            NotifyPropertyChanged("WarmupButtonText");
        }

        public void StopWarmup()
        {
            warmupTimer.Stop();

            if (warmupWatcher != null)
            {
                warmupWatcher.Stop();
                warmupWatcher = null;
            }

            isWarmupActive = false;
            WarmupStatusText = "Warmup vypnut�.";
            NotifyPropertyChanged("WarmupButtonText");
        }

        public void SetTrackColor(string colorHex)
        {
            if (string.IsNullOrWhiteSpace(colorHex))
            {
                return;
            }

            var normalized = colorHex.Trim().ToLowerInvariant();
            if (!normalized.StartsWith("#"))
            {
                normalized = "#" + normalized;
            }

            if (normalized.Length != 7)
            {
                return;
            }

            CurrentTrackColorHex = normalized;
        }

        private void StartTrackingInternal()
        {
            if (isWarmupActive)
            {
                StopWarmup();
            }

            if (isTrackingStarted)
            {
                return;
            }

            watcher = new GeoCoordinateWatcher(GeoPositionAccuracy.High)
            {
                MovementThreshold = 0
            };

            watcher.PositionChanged += Watcher_PositionChanged;
            watcher.StatusChanged += Watcher_StatusChanged;
            watcher.Start();
            StartAccelerometer();
            StartCompass();

            autoSaveTimer.Start();
            forcedSampleTimer.Start();
            StartPowerMonitor();
            isTrackingStarted = true;
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartTrackingInternal: completed at {0:O}", DateTime.Now));
            // Add a live entry to the archived list so user can tap and analyze current session
            AddLiveArchivedTrackItem();
            PhoneApplicationService.Current.UserIdleDetectionMode = IdleDetectionMode.Disabled;
        }

        private void StopWatcherAndTimer()
        {
            autoSaveTimer.Stop();
            forcedSampleTimer.Stop();
            StopLiveAutoAnalysis();
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StopWatcherAndTimer: live auto-analysis stopped at {0:O}", DateTime.Now));

            if (isWarmupActive)
            {
                StopWarmup();
            }

            if (watcher != null)
            {
                watcher.PositionChanged -= Watcher_PositionChanged;
                watcher.StatusChanged -= Watcher_StatusChanged;
                watcher.Stop();
                watcher = null;
            }

            StopAccelerometer();
            StopCompass();
            isTrackingStarted = false;
            // Remove live archived entry when tracking stops
            RemoveLiveArchivedTrackItem();
            PhoneApplicationService.Current.UserIdleDetectionMode = IdleDetectionMode.Enabled;
            NotifyPropertyChanged("TrackingStatusText");
            NotifyPropertyChanged("CanStartTracking");
            NotifyPropertyChanged("CanPauseTracking");
            NotifyPropertyChanged("CanStopTracking");
        }

        public void SaveState()
        {
            var snapshot = new TrackSessionState
            {
                Samples = Samples.ToList(),
                BatteryReadings = BatteryReadings.ToList(),
                SavedUtc = DateTime.UtcNow,
                LastFullAnalysisUtc = lastFullAnalysisUtc,
                Status = TrackingStatus,
                CurrentTrackColorHex = CurrentTrackColorHex,
                CurrentSessionStartIndex = currentSessionStartIndex
            };
            SaveStateAtomically(SessionStateFileName, snapshot);
            lastPersistUtc = DateTime.UtcNow;
        }

        public void LoadState()
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                TrackSessionState snapshot = null;
                
                // Try to load primary file first
                if (store.FileExists(SessionStateFileName))
                {
                    try
                    {
                        snapshot = LoadStateFromFile(store, SessionStateFileName);
                    }
                    catch
                    {
                        // Primary corrupted; try backup
                    }
                }

                // If primary failed or doesn't exist, try backup
                if (snapshot == null && store.FileExists(SessionStateFileName + BackupSuffix))
                {
                    try
                    {
                        snapshot = LoadStateFromFile(store, SessionStateFileName + BackupSuffix);
                        // Successfully loaded from backup; restore it as primary
                        if (store.FileExists(SessionStateFileName))
                        {
                            store.DeleteFile(SessionStateFileName);
                        }
                        store.CopyFile(SessionStateFileName + BackupSuffix, SessionStateFileName, true);
                    }
                    catch
                    {
                        // Both primary and backup corrupted; give up
                    }
                }

                if (snapshot == null || snapshot.Samples == null)
                {
                    NotifySampleCountChanged();
                    NotifyPropertyChanged("TrackingStatusText");
                    NotifyPropertyChanged("CanStartTracking");
                    NotifyPropertyChanged("CanPauseTracking");
                    NotifyPropertyChanged("CanStopTracking");
                    return;
                }

                Samples.Clear();
                foreach (var sample in snapshot.Samples)
                {
                    if (string.IsNullOrWhiteSpace(sample.ColorHex))
                    {
                        sample.ColorHex = "#ff0000";
                    }

                    Samples.Add(sample);
                }

                BatteryReadings = snapshot.BatteryReadings ?? new List<BatteryReading>();
                lastFullAnalysisUtc = snapshot.LastFullAnalysisUtc;

                TrackingStatus = snapshot.Status;
                currentSessionStartIndex = snapshot.CurrentSessionStartIndex;
                if (currentSessionStartIndex < 0)
                {
                    currentSessionStartIndex = 0;
                }

                if (currentSessionStartIndex > Samples.Count)
                {
                    currentSessionStartIndex = Samples.Count;
                }

                if (!string.IsNullOrWhiteSpace(snapshot.CurrentTrackColorHex))
                {
                    currentTrackColorHex = snapshot.CurrentTrackColorHex;
                }

                if (Samples.Count > 0)
                {
                    UpdateDisplayFromSample(Samples[Samples.Count - 1]);
                }
                else
                {
                    UpdateEmptyDisplay();
                }

                UpdateSessionSummaryTexts(ArchivedTrackAnalysisSections != null ? ArchivedTrackAnalysisSections.ToList() : new List<SkiSection>());

                // Auto-resume tracking if it was running before app closed
                if (TrackingStatus == TrackingSessionStatus.Running)
                {
                    StartTrackingInternal();
                    StartLiveAutoAnalysis();
                    UpdateLiveTile();
                    Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "LoadState: Auto-resumed tracking with live auto-analysis at {0:O}", DateTime.Now));
                }
                else if (TrackingStatus == TrackingSessionStatus.Paused)
                {
                    StartPowerMonitor();
                    Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "LoadState: restored paused session and battery monitoring at {0:O}", DateTime.Now));
                }
            }

            NotifySampleCountChanged();
            NotifyPropertyChanged("TrackingStatusText");
            NotifyPropertyChanged("CanStartTracking");
            NotifyPropertyChanged("CanPauseTracking");
            NotifyPropertyChanged("CanStopTracking");
        }

        public void LoadArchivedTracks()
        {
            List<ArchivedTrackItem> items = null;

            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                if (store.FileExists(ArchiveIndexFileName))
                {
                    try
                    {
                        using (var stateStream = new IsolatedStorageFileStream(ArchiveIndexFileName, FileMode.Open, FileAccess.Read, store))
                        {
                            var serializer = new XmlSerializer(typeof(List<ArchivedTrackItem>));
                            items = serializer.Deserialize(stateStream) as List<ArchivedTrackItem>;
                        }
                    }
                    catch
                    {
                        items = new List<ArchivedTrackItem>();
                    }
                }
                else
                {
                    items = new List<ArchivedTrackItem>();
                }
            }

            ArchivedTracks.Clear();
            foreach (var item in items.OrderByDescending(i => i.StartUtc))
            {
                if (item != null && string.IsNullOrWhiteSpace(item.ImagePath))
                {
                    var archivedSession = LoadArchivedSession(item.FileName);
                    item.ImagePath = ResolveResortImagePath(archivedSession != null ? archivedSession.Samples : null);
                }

                ArchivedTracks.Add(item);
            }
        }

        private void AddLiveArchivedTrackItem()
        {
            // Don't duplicate
            if (ArchivedTracks.Any(i => i != null && i.IsLive)) return;

            var sessionSamples = Samples != null ? Samples.ToList() : new List<GpsSample>();
            var start = sessionSamples.Count > 0 ? sessionSamples[0].UtcTimestamp : DateTime.UtcNow;
            var end = sessionSamples.Count > 0 ? sessionSamples[sessionSamples.Count - 1].UtcTimestamp : DateTime.UtcNow;

            var item = new ArchivedTrackItem
            {
                FileName = string.Empty,
                ImagePath = ResolveResortImagePath(sessionSamples),
                StartUtc = start,
                EndUtc = end,
                PointCount = sessionSamples.Count,
                IsLive = true
            };

            ArchivedTracks.Insert(0, item);
            NotifyPropertyChanged("ArchivedTracks");
        }

        private void RemoveLiveArchivedTrackItem()
        {
            var live = ArchivedTracks.FirstOrDefault(i => i != null && i.IsLive);
            if (live != null)
            {
                ArchivedTracks.Remove(live);
                NotifyPropertyChanged("ArchivedTracks");
            }
        }

        public async Task AnalyzeCurrentSessionAsync()
        {
            if (IsAnalyzingArchivedTrack) return;

            IsAnalyzingArchivedTrack = true;
            ArchivedTrackAnalysisStatusText = "Aktualizuji aktuální session...";
            ArchivedTrackAnalysisSummaryText = string.Empty;
            ArchivedTrackAnalysisProgressText = string.Empty;
            ArchivedTrackAnalysisProgressValue = 0;
            ArchivedTrackAnalysisProgressVisibility = Visibility.Visible;
            ArchivedTrackAnalysisSections.Clear();
            AnalysisRideItems.Clear();
            AnalyzedTrackPoints = new List<TrackPoint>();
            SelectedMapSection = null;
            AnalysisResultVisibility = Visibility.Collapsed;
            UpdateLiveTile("Aktualizace");

            try
            {
                LoadResortMetadata();
                var sessionSamples = Samples != null ? Samples.ToList() : new List<GpsSample>();
                // If DisplayEndMinutes > 0, trim the snapshot to that end time (minutes from session start)
                if (DisplayEndMinutes > 0 && sessionSamples.Count > 0)
                {
                    var startTime = sessionSamples[0].UtcTimestamp;
                    var endTime = startTime.AddMinutes(DisplayEndMinutes);
                    sessionSamples = sessionSamples.Where(s => s.UtcTimestamp <= endTime).ToList();
                    if (sessionSamples.Count == 0)
                    {
                        ArchivedTrackAnalysisStatusText = "Vybran� �asov� okno neobsahuje ��dn� body.";
                        return;
                    }
                }
                if (sessionSamples == null || sessionSamples.Count == 0)
                {
                    ArchivedTrackAnalysisStatusText = "Aktu�ln� z�znam neobsahuje ��dn� body.";
                    return;
                }

                var points = sessionSamples
                    .Where(sample => sample != null)
                    .Select(sample => new TrackPoint
                    {
                        Latitude = sample.Latitude,
                        Longitude = sample.Longitude,
                        Altitude = sample.Altitude,
                        AccuracyMeters = sample.AccuracyMeters,
                        UtcTimestamp = sample.UtcTimestamp,
                        TimezoneOffsetMinutes = sample.TimezoneOffsetMinutes,
                        ColorHex = sample.ColorHex
                    })
                    .ToList();

                if (points.Count == 0)
                {
                    ArchivedTrackAnalysisStatusText = "Aktu�ln� z�znam neobsahuje ��dn� platn� body.";
                    return;
                }

                var progressHandler = new Action<SkiRunAnalysisProgress>(progress =>
                {
                    dispatcher.BeginInvoke(() =>
                    {
                        ArchivedTrackAnalysisStatusText = progress.StatusText;
                        ArchivedTrackAnalysisProgressValue = progress.ProgressPercentage;
                        ArchivedTrackAnalysisProgressText = string.Format(CultureInfo.InvariantCulture, "{0:0}% ({1}/{2})", progress.ProgressPercentage, progress.ProcessedPoints, progress.TotalPoints);
                    });
                });

                var result = await Task.Run(() => skiRunAnalyzer.Analyze(points, "CURRENT_SESSION", AnalysisOptions.CreateDefault(), progressHandler));

                // Resort detection
                List<SlopeDefinition> detectedSlopes = null;
                List<LiftDefinition> detectedLifts = null;
                if (loadedResort != null)
                {
                    skiRunAnalyzer.DetectSlopesAndLifts(points, loadedResort, out detectedSlopes, out detectedLifts);
                }

                dispatcher.BeginInvoke(() =>
                {
                    ArchivedTrackAnalysisSections.Clear();
                    foreach (var section in result.Sections)
                    {
                        ArchivedTrackAnalysisSections.Add(section);
                    }

                    AnalyzedTrackPoints = points;
                    SelectedMapSection = result.Sections.FirstOrDefault(section =>
                        section.Type == SkiSectionType.Downhill ||
                        section.Type == SkiSectionType.Uphill ||
                        section.Type == SkiSectionType.Waiting);

                    ArchivedTrackAnalysisStatusText = "Anal�za dokon�ena.";
                    ArchivedTrackAnalysisSummaryText = result.SummaryText;
                    ArchivedTrackAnalysisProgressValue = 100;
                    ArchivedTrackAnalysisProgressText = string.Format(CultureInfo.InvariantCulture, "100% ({0}/{0})", result.AnalyzedPointCount);
                    ArchivedTrackAnalysisProgressVisibility = Visibility.Visible;
                    ApplyAnalysisSummary(result, points, detectedSlopes ?? new List<SlopeDefinition>(), detectedLifts ?? new List<LiftDefinition>());
                    AnalysisResultVisibility = Visibility.Visible;
                    lastFullAnalysisUtc = DateTime.UtcNow;
                    SaveState();
                    try { AnalysisUpdated?.Invoke(); } catch { }
                    UpdateLiveTile();
                });
            }
            catch (Exception ex)
            {
                ArchivedTrackAnalysisStatusText = "Anal�za se nezda�ila: " + ex.Message;
            }
            finally
            {
                IsAnalyzingArchivedTrack = false;
            }
        }

        private void LoadResortMetadata()
        {
            if (loadedResort != null)
            {
                return;
            }

            loadedResort = ResortMetadataLoader.LoadResort("Data/Resorts/jasna.xml");
        }

        public async Task AnalyzeArchivedTrackAsync(ArchivedTrackItem archivedTrack)
        {
            if (archivedTrack == null || string.IsNullOrWhiteSpace(archivedTrack.FileName) || IsAnalyzingArchivedTrack)
            {
                return;
            }

            IsAnalyzingArchivedTrack = true;
            ArchivedTrackAnalysisStatusText = "Na��t�m archivn� z�znam...";
            ArchivedTrackAnalysisSummaryText = string.Empty;
            ArchivedTrackAnalysisProgressText = string.Empty;
            ArchivedTrackAnalysisProgressValue = 0;
            ArchivedTrackAnalysisProgressVisibility = Visibility.Visible;
            ArchivedTrackAnalysisSections.Clear();
            AnalysisRideItems.Clear();
            AnalyzedTrackPoints = new List<TrackPoint>();
            SelectedMapSection = null;
            AnalysisResultVisibility = Visibility.Collapsed;
            UpdateLiveTile("Aktualizace");

            try
            {
                LoadResortMetadata();
                var session = LoadArchivedSession(archivedTrack.FileName);
                if (session == null || session.Samples == null || session.Samples.Count == 0)
                {
                    ArchivedTrackAnalysisStatusText = "Archiv neobsahuje ��dn� body.";
                    return;
                }

                var points = session.Samples
                    .Where(sample => sample != null)
                    .Select(sample => new TrackPoint
                    {
                        Latitude = sample.Latitude,
                        Longitude = sample.Longitude,
                        Altitude = sample.Altitude,
                        AccuracyMeters = sample.AccuracyMeters,
                        UtcTimestamp = sample.UtcTimestamp,
                        TimezoneOffsetMinutes = sample.TimezoneOffsetMinutes,
                        ColorHex = sample.ColorHex
                    })
                    .ToList();

                if (points.Count == 0)
                {
                    ArchivedTrackAnalysisStatusText = "Archiv neobsahuje ��dn� platn� body.";
                    return;
                }

                var progressHandler = new Action<SkiRunAnalysisProgress>(progress =>
                {
                    dispatcher.BeginInvoke(() =>
                    {
                        ArchivedTrackAnalysisStatusText = progress.StatusText;
                        ArchivedTrackAnalysisProgressValue = progress.ProgressPercentage;
                        ArchivedTrackAnalysisProgressText = string.Format(CultureInfo.InvariantCulture, "{0:0}% ({1}/{2})", progress.ProgressPercentage, progress.ProcessedPoints, progress.TotalPoints);
                    });
                });

                var result = await Task.Run(() => skiRunAnalyzer.Analyze(points, archivedTrack.FileName, AnalysisOptions.CreateDefault(), progressHandler));

                // Resort detection
                List<SlopeDefinition> detectedSlopes = null;
                List<LiftDefinition> detectedLifts = null;
                if (loadedResort != null)
                {
                    skiRunAnalyzer.DetectSlopesAndLifts(points, loadedResort, out detectedSlopes, out detectedLifts);
                    // TODO: Optionally, enhance uphill detection here using detectedLifts
                }

                dispatcher.BeginInvoke(() =>
                {
                    ArchivedTrackAnalysisSections.Clear();
                    foreach (var section in result.Sections)
                    {
                        ArchivedTrackAnalysisSections.Add(section);
                    }

                    AnalyzedTrackPoints = points;
                    SelectedMapSection = result.Sections.FirstOrDefault(section =>
                        section.Type == SkiSectionType.Downhill ||
                        section.Type == SkiSectionType.Uphill ||
                        section.Type == SkiSectionType.Waiting);

                    ArchivedTrackAnalysisStatusText = "Anal�za dokon�ena.";
                    ArchivedTrackAnalysisSummaryText = result.SummaryText;
                    ArchivedTrackAnalysisProgressValue = 100;
                    ArchivedTrackAnalysisProgressText = string.Format(CultureInfo.InvariantCulture, "100% ({0}/{0})", result.AnalyzedPointCount);
                    ArchivedTrackAnalysisProgressVisibility = Visibility.Visible;
                    ApplyAnalysisSummary(result, points, detectedSlopes ?? new List<SlopeDefinition>(), detectedLifts ?? new List<LiftDefinition>());
                    AnalysisResultVisibility = Visibility.Visible;
                    try { AnalysisUpdated?.Invoke(); } catch { }
                    UpdateLiveTile();
                });
            }
            catch (Exception ex)
            {
                ArchivedTrackAnalysisStatusText = "Anal�za se nezda�ila: " + ex.Message;
            }
            finally
            {
                IsAnalyzingArchivedTrack = false;
            }
        }

        private void ApplyAnalysisSummary(SkiRunAnalysisResult result, IList<TrackPoint> points, IList<SlopeDefinition> detectedSlopes, IList<LiftDefinition> detectedLifts)
        {
            var upSections = result.Sections.Where(section => section.Type == SkiSectionType.Uphill).ToList();
            var downSections = result.Sections.Where(section => section.Type == SkiSectionType.Downhill).ToList();
            var waitSections = result.Sections.Where(section => section.Type == SkiSectionType.Waiting).ToList();

            var upTime = TimeSpan.FromSeconds(upSections.Sum(section => section.Duration.TotalSeconds));
            var downTime = TimeSpan.FromSeconds(downSections.Sum(section => section.Duration.TotalSeconds));
            var waitingTime = TimeSpan.FromSeconds(waitSections.Sum(section => section.Duration.TotalSeconds));

            UpRideCountText = upSections.Count.ToString(CultureInfo.InvariantCulture);
            DownRideCountText = downSections.Count.ToString(CultureInfo.InvariantCulture);
            UpRideTimeText = FormatTimeSpan(upTime);
            DownRideTimeText = FormatTimeSpan(downTime);
            WaitingTimeText = FormatTimeSpan(waitingTime);

            var liftTime = TimeSpan.Zero;
            if (detectedLifts != null && detectedLifts.Count > 0)
            {
                liftTime = upTime;
            }

            LiftTimeText = FormatTimeSpan(liftTime);

            UpdateSessionSummaryTexts(result.Sections);

            AnalysisRideItems.Clear();
            for (var sectionIndex = 0; sectionIndex < result.Sections.Count; sectionIndex++)
            {
                var section = result.Sections[sectionIndex];
                // Include all section types (including Transfer) so user can inspect algorithm output
                // previously Transfers were skipped here which hid them from the analysis result list

                var bestLift = section.Type == SkiSectionType.Uphill
                    ? GetBestLiftForSection(points, section, detectedLifts)
                    : null;

                var item = new AnalysisRideItem
                {
                    Section = section,
                    TypeText = section.TypeText,
                    DurationText = section.DurationText,
                    IconSource = GetAnalysisRideIconSource(section, bestLift),
                    SummaryText = BuildRideSummaryText(section),
                    TargetText = string.Empty,
                    TargetTextVisibility = Visibility.Collapsed,
                    ViaText = string.Empty,
                    ViaTextVisibility = Visibility.Collapsed,
                    LiftText = string.Empty,
                    LiftTextVisibility = Visibility.Collapsed,
                    LiftRouteText = string.Empty,
                    LiftRouteTextVisibility = Visibility.Collapsed
                };

                var names = GetSlopeNamesForSection(points, section, detectedSlopes);
                var liftNames = GetLiftNamesForSection(points, section, detectedLifts);

                if (section.Type == SkiSectionType.Downhill)
                {
                    var targetFromNextLift = GetNextUphillStartStationName(result.Sections, sectionIndex, points, detectedLifts);
                    if (!string.IsNullOrWhiteSpace(targetFromNextLift))
                    {
                        item.TargetText = "Cílová destinace: " + targetFromNextLift;
                        item.TargetTextVisibility = Visibility.Visible;
                    }
                    else
                    {
                        item.TargetText = names.Count > 0 ? "Cílová destinace: " + names[0] : "Cílová destinace: nezjištěno";
                        item.TargetTextVisibility = Visibility.Visible;
                    }

                    if (names.Count > 1)
                    {
                        item.ViaText = "Přes: " + string.Join(", ", names.Skip(1).ToArray());
                        item.ViaTextVisibility = Visibility.Visible;
                    }
                    else if (names.Count == 1)
                    {
                        item.ViaText = "Přes: " + names[0];
                        item.ViaTextVisibility = Visibility.Visible;
                    }
                }
                else if (section.Type == SkiSectionType.Uphill)
                {
                    if (bestLift != null)
                    {
                        item.LiftText = "Lanovka: " + bestLift.Name;
                        item.LiftRouteText = BuildLiftRouteText(bestLift);
                        item.LiftTextVisibility = Visibility.Visible;
                        if (!string.IsNullOrWhiteSpace(item.LiftRouteText))
                        {
                            item.LiftRouteTextVisibility = Visibility.Visible;
                        }
                    }
                    else
                    {
                        item.LiftText = liftNames.Count > 0 ? "Lanovka: " + liftNames[0] : "Lanovka: nezjištěno";
                        item.LiftTextVisibility = Visibility.Visible;
                    }
                }

                AnalysisRideItems.Add(item);
            }
        }

        private static string BuildLiftRouteText(LiftDefinition lift)
        {
            if (lift == null)
            {
                return string.Empty;
            }

            var startName = lift.StartStation != null ? lift.StartStation.Name : null;
            var endName = lift.EndStation != null ? lift.EndStation.Name : null;

            if (string.IsNullOrWhiteSpace(startName) && string.IsNullOrWhiteSpace(endName))
            {
                return string.Empty;
            }

            if (string.IsNullOrWhiteSpace(startName))
            {
                return "Odkud kam: ? → " + endName;
            }

            if (string.IsNullOrWhiteSpace(endName))
            {
                return "Odkud kam: " + startName + " → ?";
            }

            return "Odkud kam: " + startName + " → " + endName;
        }

        private static string BuildRideSummaryText(SkiSection section)
        {
            if (section == null)
            {
                return string.Empty;
            }

            return string.Format(
                CultureInfo.InvariantCulture,
                "Body:{0} • m:{1:0} • Δh:{2:0}m",
                section.PointCount,
                section.DistanceMeters,
                section.AltitudeChangeMeters);
        }

        private BitmapImage GetAnalysisRideIconSource(SkiSection section, LiftDefinition lift)
        {
            if (section == null)
            {
                return null;
            }

            if (section.Type == SkiSectionType.Downhill)
            {
                return LoadEmbeddedIcon("downhill.png");
            }

            if (section.Type != SkiSectionType.Uphill || lift == null)
            {
                return null;
            }

            return LoadEmbeddedIcon(GetLiftIconFileName(lift));
        }

        private static string GetLiftIconFileName(LiftDefinition lift)
        {
            if (lift == null)
            {
                return null;
            }

            var type = (lift.LiftType ?? string.Empty).Trim().ToLowerInvariant();
            if (type == "train")
            {
                return "bedruna.png";
            }

            if (type == "gondola")
            {
                return lift.Name != null && lift.Name.IndexOf("funitel", StringComparison.OrdinalIgnoreCase) >= 0
                    ? "funitel.png"
                    : "kabinka.png";
            }

            if (type == "chairlift")
            {
                return "sedacka.png";
            }

            if (type == "draglift")
            {
                return "vlek.png";
            }

            return null;
        }

        private BitmapImage LoadEmbeddedIcon(string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName))
            {
                return null;
            }

            if (embeddedIconCache.ContainsKey(fileName))
            {
                return embeddedIconCache[fileName];
            }

            try
            {
                var assembly = typeof(MainViewModel).Assembly;
                var resourceName = assembly.GetManifestResourceNames()
                    .FirstOrDefault(name => name.EndsWith("Resources.Icons." + fileName, StringComparison.OrdinalIgnoreCase) ||
                                            name.EndsWith("Resources/Icons/" + fileName, StringComparison.OrdinalIgnoreCase) ||
                                            name.EndsWith(fileName, StringComparison.OrdinalIgnoreCase));

                if (string.IsNullOrWhiteSpace(resourceName))
                {
                    Debug.WriteLine("LoadEmbeddedIcon: resource not found for " + fileName);
                    return null;
                }

                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        return null;
                    }

                    var bitmap = new BitmapImage();
                    bitmap.SetSource(stream);
                    embeddedIconCache[fileName] = bitmap;
                    return bitmap;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("LoadEmbeddedIcon failed for " + fileName + ": " + ex.Message);
                return null;
            }
        }

        private void UpdateSessionSummaryTexts(IList<SkiSection> sections)
        {
            var safeSections = sections ?? new List<SkiSection>();
            var totalMeters = safeSections.Sum(section => section.DistanceMeters);
            var totalDuration = TimeSpan.Zero;
            if (safeSections.Count > 0)
            {
                var first = safeSections.First().StartUtc;
                var last = safeSections.Last().EndUtc;
                totalDuration = last - first;
                if (totalDuration < TimeSpan.Zero)
                {
                    totalDuration = TimeSpan.Zero;
                }
            }

            SessionDistanceText = string.Format(CultureInfo.InvariantCulture, "{0:0.0} km", totalMeters / 1000.0);
            SessionDurationText = string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", (int)totalDuration.TotalHours, totalDuration.Minutes);
            SessionUphillCountText = safeSections.Count(section => section.Type == SkiSectionType.Uphill).ToString(CultureInfo.InvariantCulture);
            SessionDownhillCountText = safeSections.Count(section => section.Type == SkiSectionType.Downhill).ToString(CultureInfo.InvariantCulture);
        }

        private static string GetNextUphillStartStationName(IList<SkiSection> sections, int currentSectionIndex, IList<TrackPoint> points, IList<LiftDefinition> detectedLifts)
        {
            if (sections == null || points == null || detectedLifts == null || currentSectionIndex < 0)
            {
                return null;
            }

            for (var nextIndex = currentSectionIndex + 1; nextIndex < sections.Count; nextIndex++)
            {
                var nextSection = sections[nextIndex];

                // Skip station-area pause/transition blocks; we want the next real ride.
                if (nextSection.Type == SkiSectionType.Waiting || nextSection.Type == SkiSectionType.Transfer)
                {
                    continue;
                }

                if (nextSection.Type != SkiSectionType.Uphill)
                {
                    return null;
                }

                var bestLift = GetBestLiftForSection(points, nextSection, detectedLifts);
                if (bestLift != null)
                {
                    if (bestLift.StartStation != null && !string.IsNullOrWhiteSpace(bestLift.StartStation.Name))
                    {
                        return bestLift.StartStation.Name;
                    }

                    if (!string.IsNullOrWhiteSpace(bestLift.Name))
                    {
                        return bestLift.Name;
                    }
                }

                return null;
            }

            return null;
        }

        private static LiftDefinition GetBestLiftForSection(IList<TrackPoint> points, SkiSection section, IList<LiftDefinition> detectedLifts)
        {
            if (points == null || section == null || detectedLifts == null || detectedLifts.Count == 0)
            {
                return null;
            }

            var segment = GetSectionTrack(points, section);
            if (segment.Count < 2)
            {
                return null;
            }

            LiftDefinition bestLift = null;
            var bestCoverage = 0.0;

            foreach (var lift in detectedLifts)
            {
                var line = lift.Polyline;
                if (line == null || line.Count < 2)
                {
                    if (lift.StartStation != null && lift.StartStation.Point != null && lift.EndStation != null && lift.EndStation.Point != null)
                    {
                        line = new List<GeoPoint> { lift.StartStation.Point, lift.EndStation.Point };
                    }
                }

                if (line == null || line.Count < 2)
                {
                    continue;
                }

                var coverage = GeoDetectionHelpers.FractionOfPolylineCovered(segment, line, 15.0);
                if (coverage > bestCoverage)
                {
                    bestCoverage = coverage;
                    bestLift = lift;
                }
            }

            return bestCoverage >= 0.5 ? bestLift : null;
        }

        private static string FormatTimeSpan(TimeSpan value)
        {
            if (value < TimeSpan.Zero)
            {
                value = TimeSpan.Zero;
            }

            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", (int)value.TotalHours, value.Minutes, value.Seconds);
        }

        private static List<string> GetSlopeNamesForSection(IList<TrackPoint> points, SkiSection section, IList<SlopeDefinition> detectedSlopes)
        {
            var result = new List<string>();
            if (points == null || detectedSlopes == null || detectedSlopes.Count == 0)
            {
                return result;
            }

            var segment = GetSectionTrack(points, section);
            if (segment.Count < 2)
            {
                return result;
            }

            foreach (var slope in detectedSlopes)
            {
                if (slope == null || slope.Polygon == null || slope.Polygon.Count < 3)
                {
                    continue;
                }

                var distanceInside = GeoDetectionHelpers.DistanceInsidePolygon(segment, slope.Polygon);
                var threshold = slope.MinDistanceInside > 0 ? Math.Max(40.0, slope.MinDistanceInside * 0.35) : 60.0;
                if (distanceInside >= threshold)
                {
                    result.Add(slope.Name);
                }
            }

            return result;
        }

        private static List<string> GetLiftNamesForSection(IList<TrackPoint> points, SkiSection section, IList<LiftDefinition> detectedLifts)
        {
            var result = new List<string>();
            if (points == null || detectedLifts == null || detectedLifts.Count == 0)
            {
                return result;
            }

            var segment = GetSectionTrack(points, section);
            if (segment.Count < 2)
            {
                return result;
            }

            foreach (var lift in detectedLifts)
            {
                var line = lift.Polyline;
                if (line == null || line.Count < 2)
                {
                    if (lift.StartStation != null && lift.StartStation.Point != null && lift.EndStation != null && lift.EndStation.Point != null)
                    {
                        line = new List<GeoPoint> { lift.StartStation.Point, lift.EndStation.Point };
                    }
                }

                if (line == null || line.Count < 2)
                {
                    continue;
                }

                var coverage = GeoDetectionHelpers.FractionOfPolylineCovered(segment, line, 15.0);
                if (coverage >= 0.5)
                {
                    result.Add(lift.Name);
                }
            }

            return result;
        }

        private static List<TrackPoint> GetSectionTrack(IList<TrackPoint> points, SkiSection section)
        {
            var start = Math.Max(0, section.StartPointIndex);
            var end = Math.Min(points.Count - 1, section.EndPointIndex);
            if (end < start)
            {
                end = start;
            }

            return points.Skip(start).Take(end - start + 1).ToList();
        }

        private ArchivedTrackSession LoadArchivedSession(string fileName)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                ArchivedTrackSession session = null;

                // Try primary file first
                if (store.FileExists(fileName))
                {
                    try
                    {
                        using (var stateStream = new IsolatedStorageFileStream(fileName, FileMode.Open, FileAccess.Read, store))
                        {
                            var serializer = new XmlSerializer(typeof(ArchivedTrackSession));
                            session = serializer.Deserialize(stateStream) as ArchivedTrackSession;
                        }
                    }
                    catch
                    {
                        // Primary corrupted; try backup
                    }
                }

                // If primary failed, try backup
                if (session == null && store.FileExists(fileName + BackupSuffix))
                {
                    try
                    {
                        using (var stateStream = new IsolatedStorageFileStream(fileName + BackupSuffix, FileMode.Open, FileAccess.Read, store))
                        {
                            var serializer = new XmlSerializer(typeof(ArchivedTrackSession));
                            session = serializer.Deserialize(stateStream) as ArchivedTrackSession;
                        }
                        // Restore backup as primary
                        if (store.FileExists(fileName))
                        {
                            store.DeleteFile(fileName);
                        }
                        store.CopyFile(fileName + BackupSuffix, fileName, true);
                    }
                    catch
                    {
                        // Both corrupted; give up
                    }
                }

                return session;
            }
        }

        private void SaveArchivedTracks()
        {
            var list = ArchivedTracks.Where(item => item != null && !item.IsLive).ToList();
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            using (var stateStream = new IsolatedStorageFileStream(ArchiveIndexFileName, FileMode.Create, FileAccess.Write, store))
            {
                var serializer = new XmlSerializer(typeof(List<ArchivedTrackItem>));
                serializer.Serialize(stateStream, list);
            }
        }

        private void AddArchivedTrackItem(string fileName, DateTime startUtc, DateTime endUtc, int pointCount, IList<GpsSample> sessionSamples, string accelFileName = null)
        {
            var item = new ArchivedTrackItem
            {
                FileName = fileName,
                AccelFileName = accelFileName,
                ImagePath = ResolveResortImagePath(sessionSamples),
                StartUtc = startUtc,
                EndUtc = endUtc,
                PointCount = pointCount
            };

            ArchivedTracks.Insert(0, item);
            SaveArchivedTracks();
            NotifyPropertyChanged("ArchivedTracks");
        }

        public void SetArchivedTrackLabel(ArchivedTrackItem item, string label)
        {
            if (item == null || item.IsLive)
            {
                return;
            }

            var trimmed = string.IsNullOrWhiteSpace(label) ? null : label.Trim();
            item.Label = trimmed;
            SaveArchivedTracks();
        }

        // Public Documents as seen from the file system; used when the Documents library API refuses (and for the interop-unlocked path).
        private const string PublicDocumentsPath = @"C:\Data\Users\Public\Documents";

        // Copies the archived track to Documents\GpxSkiTracker. Returns a status message for the UI.
        public async Task<string> ExportArchivedTrackAsync(ArchivedTrackItem item, bool exportXml, bool exportGpx, bool exportAccel = false)
        {
            if (item == null || item.IsLive || string.IsNullOrWhiteSpace(item.FileName))
            {
                return "Tento záznam nelze exportovat.";
            }

            var baseName = System.IO.Path.GetFileNameWithoutExtension(item.FileName);
            var exported = new List<string>();
            var notes = new List<string>();

            try
            {
                Windows.Storage.StorageFolder exportFolder = null;
                try
                {
                    exportFolder = await Windows.Storage.KnownFolders.DocumentsLibrary.CreateFolderAsync(ExportFolderName, Windows.Storage.CreationCollisionOption.OpenIfExists);
                }
                catch (UnauthorizedAccessException ex)
                {
                    Debug.WriteLine("DocumentsLibrary.CreateFolderAsync denied: " + ex.Message);
                    notes.Add("složku nelze vytvořit přes knihovnu Dokumentů");
                }

                if (exportXml)
                {
                    var xmlBytes = ReadArchivedFileBytes(item.FileName);
                    if (xmlBytes == null)
                    {
                        return "Soubor záznamu nebyl nalezen.";
                    }

                    exported.Add(await SaveExportFileAsync(exportFolder, baseName + ".xml", xmlBytes, notes));
                }

                if (exportGpx)
                {
                    var session = LoadArchivedSession(item.FileName);
                    if (session == null || session.Samples == null || session.Samples.Count == 0)
                    {
                        return "Záznam neobsahuje žádné body.";
                    }

                    var gpxBytes = new UTF8Encoding(false).GetBytes(BuildGpx(session.Samples, item.Label));
                    exported.Add(await SaveExportFileAsync(exportFolder, baseName + ".gpx", gpxBytes, notes));
                }

                if (exportAccel)
                {
                    if (string.IsNullOrWhiteSpace(item.AccelFileName))
                    {
                        return "Záznam nemá uložená data akcelerometru.";
                    }

                    var accelBytes = ReadArchivedFileBytes(item.AccelFileName);
                    if (accelBytes == null)
                    {
                        return "Soubor akcelerometru nebyl nalezen.";
                    }

                    exported.Add(await SaveExportFileAsync(exportFolder, baseName + AccelLogFormat.FileExtension, accelBytes, notes));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("ExportArchivedTrackAsync failed: " + ex);
                return "Export se nezdařil: " + ex.GetType().Name + ": " + ex.Message + (notes.Count > 0 ? " (" + string.Join("; ", notes) + ")" : string.Empty);
            }

            return "Exportováno do Dokumenty\\" + ExportFolderName + ": " + string.Join(", ", exported) + (notes.Count > 0 ? "\n(" + string.Join("; ", notes) + ")" : string.Empty);
        }

        // Tries, in this order: the Documents library API; plain file system access to the same folder (works on an interop-unlocked
        // phone with ID_CAP_INTEROPSERVICES); the library API with the extension ".xml" appended, a type every install may create.
        // Returns the name of the file that was written.
        private async Task<string> SaveExportFileAsync(Windows.Storage.StorageFolder folder, string fileName, byte[] bytes, List<string> notes)
        {
            if (folder != null)
            {
                try
                {
                    var file = await folder.CreateFileAsync(fileName, Windows.Storage.CreationCollisionOption.GenerateUniqueName);
                    await Windows.Storage.FileIO.WriteBytesAsync(file, bytes);
                    return file.Name;
                }
                catch (UnauthorizedAccessException ex)
                {
                    Debug.WriteLine("Documents library denied " + fileName + ": " + ex.Message);
                    notes.Add(fileName + " zamítnut knihovnou Dokumentů");
                }
            }

            try
            {
                var directory = folder != null && !string.IsNullOrEmpty(folder.Path) ? folder.Path : System.IO.Path.Combine(PublicDocumentsPath, ExportFolderName);
                System.IO.Directory.CreateDirectory(directory);
                var name = System.IO.Path.GetFileNameWithoutExtension(fileName);
                var extension = System.IO.Path.GetExtension(fileName);
                for (var attempt = 0; attempt < 100; attempt++)
                {
                    var candidate = attempt == 0 ? fileName : name + " (" + attempt + ")" + extension;
                    try
                    {
                        using (var stream = new System.IO.FileStream(System.IO.Path.Combine(directory, candidate), FileMode.CreateNew, FileAccess.Write))
                        {
                            stream.Write(bytes, 0, bytes.Length);
                        }

                        notes.Add(candidate + " zapsán přímo do souborového systému");
                        return candidate;
                    }
                    catch (IOException) when (File.Exists(System.IO.Path.Combine(directory, candidate)))
                    {
                        // name taken, try the next one
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("File system export of " + fileName + " failed: " + ex.GetType().Name + ": " + ex.Message);
                notes.Add("přímý zápis selhal: " + ex.GetType().Name);
            }

            if (folder == null)
            {
                throw new UnauthorizedAccessException("Do složky Dokumenty nelze zapisovat.");
            }

            var fallback = await folder.CreateFileAsync(fileName + ".xml", Windows.Storage.CreationCollisionOption.GenerateUniqueName);
            await Windows.Storage.FileIO.WriteBytesAsync(fallback, bytes);
            notes.Add("uloženo jako " + fallback.Name);
            return fallback.Name;
        }
        private byte[] ReadArchivedFileBytes(string fileName)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                var source = store.FileExists(fileName) ? fileName : fileName + BackupSuffix;
                if (!store.FileExists(source))
                {
                    return null;
                }

                using (var stream = new IsolatedStorageFileStream(source, FileMode.Open, FileAccess.Read, store))
                using (var buffer = new MemoryStream())
                {
                    stream.CopyTo(buffer);
                    return buffer.ToArray();
                }
            }
        }

        // Moves the accelerometer log of the finished recording next to its archived XML; returns the new name, or null when there is no log.
        private string ArchiveAccelLog(string archivedXmlFileName)
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    var currentName = AccelerometerRecorder.CurrentLogFileName;
                    if (!store.FileExists(currentName))
                    {
                        return null;
                    }

                    long length;
                    using (var stream = new IsolatedStorageFileStream(currentName, FileMode.Open, FileAccess.Read, store))
                    {
                        length = stream.Length;
                    }

                    if (length <= AccelLogFormat.HeaderSize)
                    {
                        store.DeleteFile(currentName);
                        return null;
                    }

                    var archivedName = System.IO.Path.ChangeExtension(archivedXmlFileName, AccelLogFormat.FileExtension);
                    if (store.FileExists(archivedName))
                    {
                        store.DeleteFile(archivedName);
                    }

                    store.MoveFile(currentName, archivedName);
                    return archivedName;
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("ArchiveAccelLog failed: " + ex.Message);
                return null;
            }
        }

        private void DeleteCurrentAccelLog()
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (store.FileExists(AccelerometerRecorder.CurrentLogFileName))
                    {
                        store.DeleteFile(AccelerometerRecorder.CurrentLogFileName);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("DeleteCurrentAccelLog failed: " + ex.Message);
            }
        }

        private void ArchiveSessionXml(string fileName, DateTime startUtc, DateTime endUtc, IEnumerable<GpsSample> sessionSamples, IEnumerable<BatteryReading> batteryReadings)
        {
            var payload = new ArchivedTrackSession
            {
                StartUtc = startUtc,
                EndUtc = endUtc,
                Samples = sessionSamples.ToList(),
                BatteryReadings = batteryReadings != null ? batteryReadings.ToList() : new List<BatteryReading>()
            };
            ArchiveSessionXmlAtomically(fileName, payload);
        }

        private string ResolveResortImagePath(IList<GpsSample> sessionSamples)
        {
            if (sessionSamples == null || sessionSamples.Count == 0)
            {
                return null;
            }

            LoadResortMetadata();
            if (loadedResort == null || loadedResort.Bounds == null || string.IsNullOrWhiteSpace(loadedResort.Image))
            {
                return null;
            }

            var firstSample = sessionSamples.FirstOrDefault(sample => sample != null);
            if (firstSample == null)
            {
                return null;
            }

            var bounds = loadedResort.Bounds;
            var minLat = Math.Min(bounds.TopLeft.Latitude, bounds.BottomRight.Latitude);
            var maxLat = Math.Max(bounds.TopLeft.Latitude, bounds.BottomRight.Latitude);
            var minLon = Math.Min(bounds.TopLeft.Longitude, bounds.BottomRight.Longitude);
            var maxLon = Math.Max(bounds.TopLeft.Longitude, bounds.BottomRight.Longitude);

            if (firstSample.Latitude < minLat || firstSample.Latitude > maxLat || firstSample.Longitude < minLon || firstSample.Longitude > maxLon)
            {
                return null;
            }

            var normalizedImage = loadedResort.Image.Replace('\\', '/').Trim();
            if (normalizedImage.StartsWith("/", StringComparison.Ordinal))
            {
                return normalizedImage;
            }

            return "/Data/Resorts/" + normalizedImage.TrimStart('/');
        }

        private void Watcher_PositionChanged(object sender, GeoPositionChangedEventArgs<GeoCoordinate> e)
        {
            var coordinate = e.Position.Location;
            var utcTimestamp = DateTime.UtcNow;
            var fixTimestampUtc = e.Position.Timestamp.UtcDateTime;
            var timezoneOffsetMinutes = (int)DateTimeOffset.Now.Offset.TotalMinutes;

            dispatcher.BeginInvoke(() => AddSample(coordinate, utcTimestamp, timezoneOffsetMinutes, fixTimestampUtc));
        }

        private void Watcher_StatusChanged(object sender, GeoPositionStatusChangedEventArgs e)
        {
            dispatcher.BeginInvoke(() => NotifyPropertyChanged("IsDataLoaded"));
        }

        private void AutoSaveTimer_Tick(object sender, EventArgs e)
        {
            SaveState();
        }

        private async void PowerMonitorTimer_Tick(object sender, EventArgs e)
        {
            try
            {
                CaptureBatteryReading();
                await TryRefreshForegroundAnalysisAsync();
                if (TrackingStatus != TrackingSessionStatus.Stopped)
                {
                    SaveState();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("PowerMonitorTimer_Tick failed: " + ex.Message);
            }
        }

        private void ForcedSampleTimer_Tick(object sender, EventArgs e)
        {
            if (!isTrackingStarted || watcher == null)
            {
                return;
            }

            var position = watcher.Position;
            var coordinate = position.Location;
            var utcTimestamp = DateTime.UtcNow;
            var timezoneOffsetMinutes = (int)DateTimeOffset.Now.Offset.TotalMinutes;
            AddSample(coordinate, utcTimestamp, timezoneOffsetMinutes, position.Timestamp.UtcDateTime);
        }

        private void WarmupTimer_Tick(object sender, EventArgs e)
        {
            if (!isWarmupActive || warmupWatcher == null)
            {
                return;
            }

            var coordinate = warmupWatcher.Position.Location;
            if (coordinate == null || coordinate.IsUnknown)
            {
                WarmupStatusText = "Warmup b��: �ek�m na GPS fix...";
                return;
            }

            var sample = new GpsSample
            {
                Latitude = coordinate.Latitude,
                Longitude = coordinate.Longitude,
                Altitude = double.IsNaN(coordinate.Altitude) ? (double?)null : coordinate.Altitude,
                AccuracyMeters = double.IsNaN(coordinate.HorizontalAccuracy) ? (double?)null : coordinate.HorizontalAccuracy,
                UtcTimestamp = DateTime.UtcNow,
                TimezoneOffsetMinutes = (int)DateTimeOffset.Now.Offset.TotalMinutes,
                ColorHex = CurrentTrackColorHex
            };

            UpdateDisplayFromSample(sample);
            WarmupStatusText = "Warmup b��: GPS aktualizov�na.";
        }

        private void StartPowerMonitor()
        {
            if (powerMonitorTimer == null)
            {
                return;
            }

            if (!powerMonitorTimer.IsEnabled)
            {
                powerMonitorTimer.Start();
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartPowerMonitor: started at {0:O}", DateTime.Now));
            }
        }

        private void StopPowerMonitor()
        {
            if (powerMonitorTimer == null)
            {
                return;
            }

            if (powerMonitorTimer.IsEnabled)
            {
                powerMonitorTimer.Stop();
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StopPowerMonitor: stopped at {0:O}", DateTime.Now));
            }
        }

        private void StartAccelerometer()
        {
            if (accelerometer != null)
            {
                return;
            }

            try
            {
                var sensor = Windows.Devices.Sensors.Accelerometer.GetDefault();
                if (sensor == null)
                {
                    return;
                }

                // The high-rate log decides the report interval; the per-sample snapshots are happy with any.
                var recorder = PrepareAccelRecorder();
                var debugGraph = AccelSettingsStore.LoadDebugGraph();
                var interval = recorder != null ? recorder.DesiredReportIntervalMs : (debugGraph ? 20u : 100u);
                sensor.ReportInterval = Math.Max(sensor.MinimumReportInterval, interval);
                accelerometer = sensor;

                // Feeds the debug graph; it is cheap, so it runs whether or not the graph is currently shown.
                if (AccelGraph == null)
                {
                    AccelGraph = new AccelGraphBuffer(130000);
                }

                sensor.ReadingChanged += GraphSensor_ReadingChanged;
                RaiseAccelerometerStateChanged();

                if (recorder != null)
                {
                    recorder.Start(sensor);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("StartAccelerometer failed: " + ex.Message);
                accelerometer = null;
            }
        }

        private AccelerometerRecorder PrepareAccelRecorder()
        {
            accelRecorder = null;
            try
            {
                var settings = AccelSettingsStore.Load();
                if (!settings.Enabled)
                {
                    return null;
                }

                var recorder = new AccelerometerRecorder(AccelerometerRecorder.CurrentLogFileName);
                recorder.Prepare(settings);
                accelRecorder = recorder;
                return recorder;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("PrepareAccelRecorder failed: " + ex.Message);
                return null;
            }
        }

        private void StopAccelerometer()
        {
            var recorder = accelRecorder;
            accelRecorder = null;
            if (recorder != null)
            {
                recorder.Stop();
            }

            var sensor = accelerometer;
            accelerometer = null;
            if (sensor == null)
            {
                return;
            }

            RaiseAccelerometerStateChanged();

            try
            {
                sensor.ReadingChanged -= GraphSensor_ReadingChanged;
                sensor.ReportInterval = 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("StopAccelerometer failed: " + ex.Message);
            }
        }

        // Accelerometer history for the debug graph; null until the sensor has been started once.
        public AccelGraphBuffer AccelGraph { get; private set; }

        public bool IsAccelerometerRunning
        {
            get { return accelerometer != null; }
        }

        // Raised when the accelerometer is started or stopped (possibly on a non-UI thread).
        public event Action AccelerometerStateChanged;

        private void RaiseAccelerometerStateChanged()
        {
            var handler = AccelerometerStateChanged;
            if (handler != null)
            {
                handler();
            }
        }

        private void GraphSensor_ReadingChanged(Windows.Devices.Sensors.Accelerometer sender, Windows.Devices.Sensors.AccelerometerReadingChangedEventArgs args)
        {
            var buffer = AccelGraph;
            var reading = args.Reading;
            if (buffer != null && reading != null)
            {
                buffer.Add(reading.Timestamp.UtcTicks / TimeSpan.TicksPerMillisecond, reading.AccelerationX, reading.AccelerationY, reading.AccelerationZ);
            }
        }

        private void TryReadAcceleration(out double? x, out double? y, out double? z)
        {
            x = null;
            y = null;
            z = null;

            var sensor = accelerometer;
            if (sensor == null)
            {
                return;
            }

            try
            {
                var reading = sensor.GetCurrentReading();
                if (reading == null)
                {
                    return;
                }

                x = reading.AccelerationX;
                y = reading.AccelerationY;
                z = reading.AccelerationZ;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("TryReadAcceleration failed: " + ex.Message);
            }
        }

        private void StartCompass()
        {
            if (compass != null)
            {
                return;
            }

            try
            {
                var sensor = Windows.Devices.Sensors.Compass.GetDefault();
                if (sensor == null)
                {
                    return;
                }

                sensor.ReportInterval = Math.Max(sensor.MinimumReportInterval, 100u);
                compass = sensor;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("StartCompass failed: " + ex.Message);
                compass = null;
            }
        }

        private void StopCompass()
        {
            var sensor = compass;
            compass = null;
            if (sensor == null)
            {
                return;
            }

            try
            {
                sensor.ReportInterval = 0;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("StopCompass failed: " + ex.Message);
            }
        }

        private void TryReadCompass(out double? magneticDegrees, out double? trueDegrees)
        {
            magneticDegrees = null;
            trueDegrees = null;

            var sensor = compass;
            if (sensor == null)
            {
                return;
            }

            try
            {
                var reading = sensor.GetCurrentReading();
                if (reading == null)
                {
                    return;
                }

                magneticDegrees = reading.HeadingMagneticNorth;
                trueDegrees = reading.HeadingTrueNorth;
            }
            catch (Exception ex)
            {
                Debug.WriteLine("TryReadCompass failed: " + ex.Message);
            }
        }

        private void CaptureBatteryReading()
        {
            var battery = Battery.GetDefault();
            var batteryPercent = battery != null ? battery.RemainingChargePercent : 0;
            var displayAwake = PhoneApplicationService.Current.UserIdleDetectionMode == IdleDetectionMode.Disabled;

            BatteryReadings.Add(new BatteryReading
            {
                UtcTimestamp = DateTime.UtcNow,
                BatteryPercent = batteryPercent,
                IsCharging = false,
                DisplayAwake = displayAwake
            });

            Debug.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "BatteryReading: {0:yyyy-MM-dd HH:mm:ss}Z battery={1}% displayAwake={2}",
                DateTime.UtcNow,
                batteryPercent,
                displayAwake));
        }

        private void AddSample(GeoCoordinate coordinate, DateTime utcTimestamp, int timezoneOffsetMinutes, DateTime? fixTimestampUtc = null)
        {
            if (coordinate == null || coordinate.IsUnknown)
            {
                return;
            }

            if (lastSampleRecordedUtc != DateTime.MinValue && (utcTimestamp - lastSampleRecordedUtc) < MinSampleGap)
            {
                var last = Samples.Count > 0 ? Samples[Samples.Count - 1] : null;
                if (last != null)
                {
                    var lastCoord = new GeoCoordinate(last.Latitude, last.Longitude);
                    if (lastCoord.GetDistanceTo(coordinate) < MinDistanceMeters)
                    {
                        return;
                    }
                }
            }

            double? accelX, accelY, accelZ;
            TryReadAcceleration(out accelX, out accelY, out accelZ);
            double? compassMagnetic, compassTrue;
            TryReadCompass(out compassMagnetic, out compassTrue);

            var sample = new GpsSample
            {
                Latitude = coordinate.Latitude,
                Longitude = coordinate.Longitude,
                Altitude = double.IsNaN(coordinate.Altitude) ? (double?)null : coordinate.Altitude,
                AccuracyMeters = double.IsNaN(coordinate.HorizontalAccuracy) ? (double?)null : coordinate.HorizontalAccuracy,
                SpeedMetersPerSecond = double.IsNaN(coordinate.Speed) || coordinate.Speed < 0 ? (double?)null : coordinate.Speed,
                CourseDegrees = double.IsNaN(coordinate.Course) ? (double?)null : coordinate.Course,
                AccelerationX = accelX,
                AccelerationY = accelY,
                AccelerationZ = accelZ,
                CompassMagneticDegrees = compassMagnetic,
                CompassTrueDegrees = compassTrue,
                FixTimestampUtc = fixTimestampUtc,
                UtcTimestamp = utcTimestamp,
                TimezoneOffsetMinutes = timezoneOffsetMinutes,
                ColorHex = CurrentTrackColorHex
            };

            var previousSample = Samples.Count > 0 ? Samples[Samples.Count - 1] : null;
            sample.IsRepeat = previousSample != null && IsSameFix(previousSample, sample);

            Samples.Add(sample);
            lastSampleRecordedUtc = utcTimestamp;
            var sampleRecorded = SampleRecorded;
            if (sampleRecorded != null)
            {
                sampleRecorded(this, sample);
            }

            UpdateDisplayFromSample(sample);
            NotifySampleCountChanged();
            NotifyPropertyChanged("TrackingStatusText");

            if ((utcTimestamp - lastPersistUtc) >= TimeSpan.FromSeconds(30))
            {
                SaveState();
            }
        }

        private static bool IsSameFix(GpsSample a, GpsSample b)
        {
            return a.Latitude == b.Latitude &&
                   a.Longitude == b.Longitude &&
                   a.Altitude == b.Altitude &&
                   a.AccuracyMeters == b.AccuracyMeters &&
                   a.SpeedMetersPerSecond == b.SpeedMetersPerSecond &&
                   a.CourseDegrees == b.CourseDegrees;
        }

        private void UpdateDisplayFromSample(GpsSample sample)
        {
            CurrentLatitudeText = sample.Latitude.ToString("F6", CultureInfo.InvariantCulture);
            CurrentLongitudeText = sample.Longitude.ToString("F6", CultureInfo.InvariantCulture);
            CurrentAltitudeText = sample.Altitude.HasValue ? sample.Altitude.Value.ToString("F1", CultureInfo.InvariantCulture) + " m" : "-";
            CurrentAccuracyText = sample.AccuracyMeters.HasValue ? sample.AccuracyMeters.Value.ToString("F1", CultureInfo.InvariantCulture) + " m" : "-";
            LastSampleUtcText = sample.UtcTimestamp.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
            LastSampleTimezoneMinutesText = sample.TimezoneOffsetMinutes >= 0 ? "+" + sample.TimezoneOffsetMinutes.ToString(CultureInfo.InvariantCulture) : sample.TimezoneOffsetMinutes.ToString(CultureInfo.InvariantCulture);
        }

        private void UpdateEmptyDisplay()
        {
            CurrentLatitudeText = "-";
            CurrentLongitudeText = "-";
            CurrentAltitudeText = "-";
            CurrentAccuracyText = "-";
            LastSampleUtcText = "-";
            LastSampleTimezoneMinutesText = "-";
            NotifySampleCountChanged();
        }

        private void NotifySampleCountChanged()
        {
            SampleCountText = Samples.Count.ToString(CultureInfo.InvariantCulture);
        }

        private string BuildGpx(IEnumerable<GpsSample> samples, string trackName = null)
        {
            var settings = new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(false),
                Indent = true,
                OmitXmlDeclaration = false
            };

            var stringBuilder = new StringBuilder();
            using (var stringWriter = new StringWriter(stringBuilder, CultureInfo.InvariantCulture))
            using (var xmlWriter = XmlWriter.Create(stringWriter, settings))
            {
                xmlWriter.WriteStartDocument();
                xmlWriter.WriteStartElement("gpx", "http://www.topografix.com/GPX/1/1");
                xmlWriter.WriteAttributeString("version", "1.1");
                xmlWriter.WriteAttributeString("creator", "GpxSkiTracker");
                xmlWriter.WriteAttributeString("xmlns", "gpxtrk", null, "urn:gpxski-tracker:extensions");

                xmlWriter.WriteStartElement("trk");
                xmlWriter.WriteElementString("name", string.IsNullOrWhiteSpace(trackName) ? "GpxSkiTracker track" : trackName);
                xmlWriter.WriteStartElement("trkseg");

                foreach (var sample in samples)
                {
                    xmlWriter.WriteStartElement("trkpt");
                    xmlWriter.WriteAttributeString("lat", sample.Latitude.ToString(CultureInfo.InvariantCulture));
                    xmlWriter.WriteAttributeString("lon", sample.Longitude.ToString(CultureInfo.InvariantCulture));

                    if (sample.Altitude.HasValue)
                    {
                        xmlWriter.WriteElementString("ele", sample.Altitude.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    xmlWriter.WriteElementString("time", sample.UtcTimestamp.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture));
                    xmlWriter.WriteStartElement("extensions");
                    if (sample.AccuracyMeters.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "accuracy", "urn:gpxski-tracker:extensions", sample.AccuracyMeters.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    if (sample.SpeedMetersPerSecond.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "speed", "urn:gpxski-tracker:extensions", sample.SpeedMetersPerSecond.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    if (sample.IsRepeat)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "repeat", "urn:gpxski-tracker:extensions", "true");
                    }

                    if (sample.FixTimestampUtc.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "fixTime", "urn:gpxski-tracker:extensions", sample.FixTimestampUtc.Value.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
                    }

                    if (sample.CourseDegrees.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "course", "urn:gpxski-tracker:extensions", sample.CourseDegrees.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    if (sample.CompassMagneticDegrees.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "compassMagnetic", "urn:gpxski-tracker:extensions", sample.CompassMagneticDegrees.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    if (sample.CompassTrueDegrees.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "compassTrue", "urn:gpxski-tracker:extensions", sample.CompassTrueDegrees.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    if (sample.AccelerationX.HasValue && sample.AccelerationY.HasValue && sample.AccelerationZ.HasValue)
                    {
                        xmlWriter.WriteElementString("gpxtrk", "accelX", "urn:gpxski-tracker:extensions", sample.AccelerationX.Value.ToString(CultureInfo.InvariantCulture));
                        xmlWriter.WriteElementString("gpxtrk", "accelY", "urn:gpxski-tracker:extensions", sample.AccelerationY.Value.ToString(CultureInfo.InvariantCulture));
                        xmlWriter.WriteElementString("gpxtrk", "accelZ", "urn:gpxski-tracker:extensions", sample.AccelerationZ.Value.ToString(CultureInfo.InvariantCulture));
                    }

                    xmlWriter.WriteElementString("gpxtrk", "timezoneMinutes", "urn:gpxski-tracker:extensions", sample.TimezoneOffsetMinutes.ToString(CultureInfo.InvariantCulture));
                    if (!string.IsNullOrWhiteSpace(sample.ColorHex))
                    {
                        xmlWriter.WriteElementString("gpxtrk", "color", "urn:gpxski-tracker:extensions", sample.ColorHex);
                    }
                    xmlWriter.WriteEndElement();
                    xmlWriter.WriteEndElement();
                }

                xmlWriter.WriteEndElement();
                xmlWriter.WriteEndElement();
                xmlWriter.WriteEndElement();
                xmlWriter.WriteEndDocument();
            }

            return stringBuilder.ToString();
        }

        private bool SetField<T>(ref T field, T value, string propertyName)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
            {
                return false;
            }

            field = value;
            NotifyPropertyChanged(propertyName);
            return true;
        }

        public event PropertyChangedEventHandler PropertyChanged;
        public event EventHandler<GpsSample> SampleRecorded;
        public event Action AnalysisUpdated;

        private void SaveStateAtomically(string fileName, TrackSessionState snapshot)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                var tempFileName = fileName + ".tmp";
                try
                {
                    using (var tempStream = new IsolatedStorageFileStream(tempFileName, FileMode.Create, FileAccess.Write, store))
                    {
                        var serializer = new XmlSerializer(typeof(TrackSessionState));
                        serializer.Serialize(tempStream, snapshot);
                    }
                    if (store.FileExists(fileName))
                    {
                        var backupName = fileName + BackupSuffix;
                        if (store.FileExists(backupName)) store.DeleteFile(backupName);
                        store.CopyFile(fileName, backupName, true);
                    }
                    if (store.FileExists(fileName)) store.DeleteFile(fileName);
                    store.CopyFile(tempFileName, fileName, true);
                    store.DeleteFile(tempFileName);
                }
                catch { try { if (store.FileExists(tempFileName)) store.DeleteFile(tempFileName); } catch { } }
            }
        }
        private void ArchiveSessionXmlAtomically(string fileName, ArchivedTrackSession payload)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                var tempFileName = fileName + ".tmp";
                try
                {
                    using (var tempStream = new IsolatedStorageFileStream(tempFileName, FileMode.Create, FileAccess.Write, store))
                    {
                        var serializer = new XmlSerializer(typeof(ArchivedTrackSession));
                        serializer.Serialize(tempStream, payload);
                    }
                    if (store.FileExists(fileName))
                    {
                        var backupName = fileName + BackupSuffix;
                        if (store.FileExists(backupName)) store.DeleteFile(backupName);
                        store.CopyFile(fileName, backupName, true);
                    }
                    if (store.FileExists(fileName)) store.DeleteFile(fileName);
                    store.CopyFile(tempFileName, fileName, true);
                    store.DeleteFile(tempFileName);
                }
                catch { try { if (store.FileExists(tempFileName)) store.DeleteFile(tempFileName); } catch { } }
            }
        }
        private TrackSessionState LoadStateFromFile(IsolatedStorageFile store, string fileName)
        {
            using (var stateStream = new IsolatedStorageFileStream(fileName, FileMode.Open, FileAccess.Read, store))
            {
                var serializer = new XmlSerializer(typeof(TrackSessionState));
                return serializer.Deserialize(stateStream) as TrackSessionState;
            }
        }
        private void StartLiveAutoAnalysis()
        {
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartLiveAutoAnalysis: called at {0:O}, TrackingStatus={1}", DateTime.Now, TrackingStatus));
            
            if (TrackingStatus != TrackingSessionStatus.Running)
            {
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartLiveAutoAnalysis: NOT running - status is {0}, returning", TrackingStatus));
                return;
            }

            if (liveAutoAnalysisTimer != null)
            {
                Debug.WriteLine("StartLiveAutoAnalysis: timer already exists, returning");
                return;
            }

            liveAutoAnalysisTimer = new DispatcherTimer();
            liveAutoAnalysisTimer.Interval = TimeSpan.FromSeconds(LiveAutoAnalysisIntervalSeconds);
            liveAutoAnalysisTimer.Tick += async (s, e) =>
            {
                try
                {
                    Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "LiveAutoAnalysis tick at {0:O} - Samples={1}", DateTime.Now, Samples?.Count ?? 0));
                    bool awake = IsDeviceAwake();
                    if (!awake)
                    {
                        Debug.WriteLine("LiveAutoAnalysis: skipping analysis because device appears to be asleep / screen off.");
                        return;
                    }

                    Debug.WriteLine("LiveAutoAnalysis: device awake, starting incremental analysis.");
                    await AnalyzeLiveSessionIncrementalAsync();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("LiveAutoAnalysis: exception in tick handler: " + ex.Message);
                }
            };
            liveAutoAnalysisTimer.Start();
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StartLiveAutoAnalysis: timer started successfully at {0:O}, interval={1}s", DateTime.Now, LiveAutoAnalysisIntervalSeconds));
        }

        private void StopLiveAutoAnalysis()
        {
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StopLiveAutoAnalysis: called at {0:O}", DateTime.Now));
            
            if (liveAutoAnalysisTimer != null)
            {
                liveAutoAnalysisTimer.Stop();
                liveAutoAnalysisTimer = null;
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "StopLiveAutoAnalysis: timer stopped at {0:O}", DateTime.Now));
            }
            else
            {
                Debug.WriteLine("StopLiveAutoAnalysis: timer was null, nothing to stop");
            }
        }

        private async Task AnalyzeLiveSessionIncrementalAsync()
        {
            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: started at {0:O}", DateTime.Now));
            
            if (!IsDeviceAwake())
            {
                Debug.WriteLine("AnalyzeLiveSessionIncrementalAsync: device not awake, returning");
                return;
            }

            // record when analysis was started
            var analysisStart = DateTime.Now;
            dispatcher.BeginInvoke(() => { LastAnalysisTimeText = analysisStart.ToString("yyyy-MM-dd HH:mm:ss"); });

            // update live tile early so user sees progress even if analyzer finds nothing
            try { UpdateLiveTile("Aktualizace"); } catch { }

            if (Samples.Count < 1)
            {
                Debug.WriteLine("AnalyzeLiveSessionIncrementalAsync: no samples, returning");
                return;
            }

            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: Samples.Count={0}, ArchivedTrackAnalysisSections.Count={1}", Samples.Count, ArchivedTrackAnalysisSections.Count));

            int overlapSeconds;
            int startIdx = ComputeIncrementalStartIndex(Samples, ArchivedTrackAnalysisSections.ToList(), out overlapSeconds);

            if (startIdx >= Samples.Count)
            {
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: startIdx({0}) >= Samples.Count({1}), returning", startIdx, Samples.Count));
                return;
            }

            var chunk = Samples.Skip(startIdx).ToList();
            if (chunk.Count < 2)
            {
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: chunk.Count({0}) < 2, returning", chunk.Count));
                return;
            }

            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: analyzing chunk from index {0}, chunk size={1}", startIdx, chunk.Count));

            var points = chunk
                .Where(sample => sample != null)
                .Select(sample => new TrackPoint
                {
                    Latitude = sample.Latitude,
                    Longitude = sample.Longitude,
                    Altitude = sample.Altitude,
                    AccuracyMeters = sample.AccuracyMeters,
                    UtcTimestamp = sample.UtcTimestamp,
                    TimezoneOffsetMinutes = sample.TimezoneOffsetMinutes,
                    ColorHex = sample.ColorHex
                })
                .ToList();

            if (points.Count < 2)
            {
                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: points.Count({0}) < 2, returning", points.Count));
                return;
            }

            var progressHandler = new Action<SkiRunAnalysisProgress>(progress =>
            {
                dispatcher.BeginInvoke(() =>
                {
                    ArchivedTrackAnalysisStatusText = progress.StatusText;
                    ArchivedTrackAnalysisProgressValue = progress.ProgressPercentage;
                    ArchivedTrackAnalysisProgressText = string.Format(CultureInfo.InvariantCulture, "{0:0}% ({1}/{2})", progress.ProgressPercentage, progress.ProcessedPoints, progress.TotalPoints);
                });
            });

            var result = await Task.Run(() => skiRunAnalyzer.Analyze(points, "CURRENT_SESSION", AnalysisOptions.CreateDefault(), progressHandler));

            if (result == null || result.Sections == null || result.Sections.Count == 0)
            {
                Debug.WriteLine("AnalyzeLiveSessionIncrementalAsync: analyzer returned no sections");
                return;
            }

            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: analyzer returned {0} sections", result.Sections.Count));

            var merged = MergeIncrementalSections(
                ArchivedTrackAnalysisSections.ToList(),
                result.Sections.ToList(),
                overlapSeconds);

            var fullPoints = Samples
                .Where(sample => sample != null)
                .Select(sample => new TrackPoint
                {
                    Latitude = sample.Latitude,
                    Longitude = sample.Longitude,
                    Altitude = sample.Altitude,
                    AccuracyMeters = sample.AccuracyMeters,
                    UtcTimestamp = sample.UtcTimestamp,
                    TimezoneOffsetMinutes = sample.TimezoneOffsetMinutes,
                    ColorHex = sample.ColorHex
                })
                .ToList();

            List<SlopeDefinition> detectedSlopes = null;
            List<LiftDefinition> detectedLifts = null;
            if (loadedResort != null && fullPoints.Count > 1)
            {
                skiRunAnalyzer.DetectSlopesAndLifts(fullPoints, loadedResort, out detectedSlopes, out detectedLifts);
            }

            var mergedResult = new SkiRunAnalysisResult
            {
                SourceFileName = "CURRENT_SESSION",
                OriginalPointCount = fullPoints.Count,
                AnalyzedPointCount = fullPoints.Count
            };
            foreach (var mergedSection in merged)
            {
                mergedResult.Sections.Add(mergedSection);
            }

            dispatcher.BeginInvoke(() =>
            {
                ArchivedTrackAnalysisSections.Clear();
                foreach (var section in merged)
                {
                    ArchivedTrackAnalysisSections.Add(section);
                }

                UpdateSessionSummaryTexts(ArchivedTrackAnalysisSections.ToList());

                AnalyzedTrackPoints = fullPoints;
                ArchivedTrackAnalysisSummaryText = string.Format(CultureInfo.InvariantCulture, "Aktualizováno {0} sekcí.", merged.Count);
                ApplyAnalysisSummary(mergedResult, fullPoints, detectedSlopes ?? new List<SlopeDefinition>(), detectedLifts ?? new List<LiftDefinition>());

                // If no map section is selected yet, pick a sensible default: Downhill -> Uphill -> Waiting -> first
                if (SelectedMapSection == null && ArchivedTrackAnalysisSections.Count > 0)
                {
                    var def = ArchivedTrackAnalysisSections.FirstOrDefault(s => s.Type == SkiSectionType.Downhill)
                              ?? ArchivedTrackAnalysisSections.FirstOrDefault(s => s.Type == SkiSectionType.Uphill)
                              ?? ArchivedTrackAnalysisSections.FirstOrDefault(s => s.Type == SkiSectionType.Waiting)
                              ?? ArchivedTrackAnalysisSections.FirstOrDefault();
                    SelectedMapSection = def;
                }

                NotifyPropertyChanged("SelectedMapSection");

                // Notify UI pages that analysis updated so they can refresh the shared map
                try
                {
                    AnalysisUpdated?.Invoke();
                }
                catch { }
                // Update the live tile to reflect latest stats
                try { UpdateLiveTile(); } catch { }

                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture, "AnalyzeLiveSessionIncrementalAsync: completed at {0:O}, merged sections={1}", DateTime.Now, merged.Count));
            });
        }

        private bool IsDeviceAwake()
        {
            // Platform API for screen/power state may be unavailable; assume awake.
            return true;
        }

        public async Task HandleAppActivatedAsync()
        {
            foregroundAnalysisRefreshRequested = true;
            await TryRefreshForegroundAnalysisAsync();
        }

        private async Task TryRefreshForegroundAnalysisAsync()
        {
            if (!foregroundAnalysisRefreshRequested)
            {
                return;
            }

            if (IsAnalyzingArchivedTrack || TrackingStatus == TrackingSessionStatus.Stopped || Samples == null || Samples.Count < 2)
            {
                foregroundAnalysisRefreshRequested = false;
                return;
            }

            var isStale = lastFullAnalysisUtc == DateTime.MinValue || (DateTime.UtcNow - lastFullAnalysisUtc) > ForegroundAnalysisStaleThreshold;
            if (!isStale)
            {
                foregroundAnalysisRefreshRequested = false;
                return;
            }

            foregroundAnalysisRefreshRequested = false;
            await AnalyzeCurrentSessionAsync();
        }

        private int ComputeIncrementalStartIndex(IList<GpsSample> samples, IList<SkiSection> existingSections, out int overlapSeconds)
        {
            overlapSeconds = OverlapSecondsDefault;

            if (samples == null || samples.Count == 0)
            {
                return 0;
            }

            if (existingSections == null || existingSections.Count == 0)
            {
                return 0;
            }

            var lastExisting = existingSections[existingSections.Count - 1];
            var lastSample = samples[samples.Count - 1];

            int windowMinutes = MinIncrementalHistoryMinutes;

            // If last existing section is uphill and long, prefer a larger window
            if (lastExisting.Type == SkiSectionType.Uphill && lastExisting.Duration.TotalMinutes > MinIncrementalHistoryMinutes)
            {
                windowMinutes = Math.Min(MaxIncrementalHistoryMinutes, Math.Max(MinIncrementalHistoryMinutes, (int)Math.Ceiling(lastExisting.Duration.TotalMinutes) + 2));
            }
            else
            {
                // Look for uphill vertical trend in recent samples
                var lookbackStart = lastSample.UtcTimestamp.AddSeconds(-UphillTrendLookbackSeconds);
                var idx = -1;
                for (int i = samples.Count - 1; i >= 0; i--)
                {
                    if (samples[i].UtcTimestamp <= lookbackStart)
                    {
                        idx = i;
                        break;
                    }
                }

                if (idx < 0) idx = Math.Max(0, samples.Count - 1 - UphillTrendLookbackSeconds); // fallback

                var startSample = samples[Math.Max(0, idx)];
                double startAlt = startSample.Altitude ?? 0.0;
                double endAlt = lastSample.Altitude ?? 0.0;
                var deltaSeconds = (lastSample.UtcTimestamp - startSample.UtcTimestamp).TotalSeconds;
                if (deltaSeconds > 1)
                {
                    var verticalSpeed = (endAlt - startAlt) / deltaSeconds;
                    if (verticalSpeed > UphillVerticalSpeedThresholdMetersPerSecond)
                    {
                        // Strong uphill trend -> increase window
                        windowMinutes = Math.Min(MaxIncrementalHistoryMinutes, Math.Max(MinIncrementalHistoryMinutes, (int)Math.Ceiling(UphillTrendLookbackSeconds / 60.0 * 3)));
                    }
                }
            }

            var startTime = lastSample.UtcTimestamp.AddMinutes(-windowMinutes);
            int startIdx = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                if (samples[i].UtcTimestamp >= startTime)
                {
                    startIdx = i;
                    break;
                }
            }

            // Never start after the first un-analyzed sample (ensure we don't skip)
            var lastExistingEndIdx = lastExisting.EndPointIndex;
            if (startIdx > lastExistingEndIdx + 1)
            {
                startIdx = lastExistingEndIdx + 1;
            }

            if (startIdx < 0) startIdx = 0;
            if (startIdx >= samples.Count) startIdx = Math.Max(0, samples.Count - 1);

            return startIdx;
        }

        private List<SkiSection> MergeIncrementalSections(
            List<SkiSection> existing,
            List<SkiSection> newSections,
            int overlapSeconds)
        {
            if (newSections == null || newSections.Count == 0)
                return existing;

            if (existing == null || existing.Count == 0)
                return newSections;

            var firstNew = newSections[0];
            var cutoff = firstNew.StartUtc.AddSeconds(-overlapSeconds);

            // Keep only existing sections that end before the cutoff (allow small overlap)
            existing = existing.Where(s => s.EndUtc <= cutoff).ToList();

            var combined = new List<SkiSection>();
            combined.AddRange(existing);
            combined.AddRange(newSections);

            // Coalesce tiny uphill fragments into neighbors
            var merged = new List<SkiSection>();
            for (int i = 0; i < combined.Count; i++)
            {
                var sec = combined[i];
                if (sec == null)
                {
                    continue;
                }

                if (sec.Type == SkiSectionType.Uphill && sec.Duration.TotalSeconds < MinUphillMergeFragmentSeconds)
                {
                    // Try merge into previous
                    if (merged.Count > 0)
                    {
                        var prev = merged[merged.Count - 1];
                        prev.EndUtc = sec.EndUtc;
                        prev.EndPointIndex = sec.EndPointIndex;
                        prev.DistanceMeters += sec.DistanceMeters;
                        prev.AltitudeChangeMeters += sec.AltitudeChangeMeters;
                        prev.PointCount += sec.PointCount;
                        // recompute average speed
                        var prevDur = prev.Duration.TotalSeconds;
                        prev.AverageSpeedMetersPerSecond = prevDur > 0 ? prev.DistanceMeters / prevDur : prev.AverageSpeedMetersPerSecond;
                        continue;
                    }

                    // Else try merge into next
                    if (i + 1 < combined.Count)
                    {
                        var next = combined[i + 1];
                        next.StartUtc = sec.StartUtc;
                        next.StartPointIndex = sec.StartPointIndex;
                        next.DistanceMeters += sec.DistanceMeters;
                        next.AltitudeChangeMeters += sec.AltitudeChangeMeters;
                        next.PointCount += sec.PointCount;
                        var nextDur = next.Duration.TotalSeconds;
                        next.AverageSpeedMetersPerSecond = nextDur > 0 ? next.DistanceMeters / nextDur : next.AverageSpeedMetersPerSecond;
                        continue;
                    }

                    // Nothing to merge with; add as-is
                    merged.Add(sec);
                    continue;
                }

                merged.Add(sec);
            }

            return merged;
        }

        private void UpdateLiveTile(string statusText = null)
        {
            try
            {
                double totalMeters = 0.0;
                if (ArchivedTrackAnalysisSections != null && ArchivedTrackAnalysisSections.Count > 0)
                {
                    totalMeters = ArchivedTrackAnalysisSections.Sum(s => s.DistanceMeters);
                }

                string kmText = string.Format(CultureInfo.InvariantCulture, "{0:0.0} km", totalMeters / 1000.0);

                TimeSpan totalDuration = TimeSpan.Zero;
                if (ArchivedTrackAnalysisSections != null && ArchivedTrackAnalysisSections.Count > 0)
                {
                    var first = ArchivedTrackAnalysisSections.First().StartUtc;
                    var last = ArchivedTrackAnalysisSections.Last().EndUtc;
                    totalDuration = last - first;
                    if (totalDuration < TimeSpan.Zero) totalDuration = TimeSpan.Zero;
                }

                string timeText = string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", (int)totalDuration.TotalHours, totalDuration.Minutes);

                int upCount = ArchivedTrackAnalysisSections?.Count(s => s.Type == SkiSectionType.Uphill) ?? 0;
                int downCount = ArchivedTrackAnalysisSections?.Count(s => s.Type == SkiSectionType.Downhill) ?? 0;

                int sampleCount = Samples?.Count ?? 0;
                string sampleCountText = string.Format(CultureInfo.InvariantCulture, "{0} bodu", sampleCount);
                string recordingDurationText = string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", 0, 0);
                if (Samples != null && Samples.Count > 1)
                {
                    var first = Samples.First().UtcTimestamp;
                    var last = Samples.Last().UtcTimestamp;
                    var dur = last - first;
                    if (dur < TimeSpan.Zero) dur = TimeSpan.Zero;
                    recordingDurationText = string.Format(CultureInfo.InvariantCulture, "{0}h {1:00}m", (int)dur.TotalHours, dur.Minutes);
                }

                dispatcher.BeginInvoke(() => RenderLiveTileImage(kmText, timeText, upCount, downCount, sampleCount, sampleCountText, recordingDurationText, statusText));
            }
            catch { }
        }

        private void ClearLiveTile()
        {
            try
            {
                using (var iso = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    // Delete old tile files
                    try
                    {
                        var oldFiles = iso.GetFileNames("Shared/ShellContent/LiveTile_*.png");
                        foreach (var oldFile in oldFiles)
                        {
                            iso.DeleteFile("Shared/ShellContent/" + oldFile);
                        }
                    }
                    catch { }

                    // Reset tile to default (no background image, no count)
                    var primary = ShellTile.ActiveTiles.FirstOrDefault();
                    if (primary != null)
                    {
                        var data = new StandardTileData
                        {
                            BackgroundImage = new Uri("", UriKind.Relative),
                            Count = 0
                        };
                        try { primary.Update(data); } catch { }
                    }
                }
            }
            catch { }
        }

        private void RenderLiveTileImage(string kmText, string timeText, int upCount, int downCount, int sampleCount, string sampleCountText, string recordingDurationText, string statusText)
        {
            try
            {
                const int tileWidth = 336;
                const int tileHeight = 336;

                // For sections we render four separate lines (km, time, up, down).
                bool hasSections = (upCount + downCount) > 0;

                // Create WriteableBitmap using WriteableBitmapEx
                var wb = BitmapFactory.New(tileWidth, tileHeight);

                // Fill with accent color
                var accent = Color.FromArgb(255, 0x1F, 0x76, 0xD2);
                using (wb.GetBitmapContext())
                {
                    wb.Clear(accent);

                    // Load Mii.png into a WriteableBitmap via WriteableBitmapEx FromResource when possible and blit it
                    try
                    {
                        WriteableBitmap miiWb = TryLoadMiiBitmap();
                        if (miiWb != null)
                        {
                            Debug.WriteLine("RenderLiveTileImage: Mii.png loaded successfully, blitting to tile");

                            double scale = Math.Min((double)tileWidth / miiWb.PixelWidth, (double)tileHeight / miiWb.PixelHeight);
                            if (scale > 1.0)
                            {
                                scale = 1.0;
                            }

                            var targetWidth = Math.Max(1, (int)(miiWb.PixelWidth * scale));
                            var targetHeight = Math.Max(1, (int)(miiWb.PixelHeight * scale));
                            var offsetX = ((tileWidth - targetWidth) / 2) + 40;
                            var offsetY = (tileHeight - targetHeight) / 2;

                            wb.Blit(new Point(offsetX, offsetY), miiWb, new Rect(0, 0, miiWb.PixelWidth, miiWb.PixelHeight), Colors.White, WriteableBitmapExtensions.BlendMode.Alpha);
                        }
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("RenderLiveTileImage: failed to blit Mii: " + ex.Message);
                    }

                    // Draw text by rendering a Canvas to a temporary WriteableBitmap and blitting it
                    try
                    {
                        var textCanvas = new Canvas
                        {
                            Width = tileWidth,
                            Height = tileHeight,
                            Background = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0))
                        };

                        // smaller left margin and tighter vertical spacing
                        const double left = 6.0;
                        const double top = 4.0;
                        const double spacing = 2.0;
                        const double fontSize = 46.0;
                        const double smallFont = 42.0;

                        var tbKm2 = new TextBlock { Text = hasSections ? kmText : sampleCountText, FontSize = fontSize, FontWeight = FontWeights.Normal, Foreground = new SolidColorBrush(Colors.White) };
                        Canvas.SetLeft(tbKm2, left); Canvas.SetTop(tbKm2, top); textCanvas.Children.Add(tbKm2);

                        if (hasSections)
                        {
                            // Four separate lines: km, time, up, down (arrows)
                            var tbTime2 = new TextBlock { Text = timeText, FontSize = fontSize, Foreground = new SolidColorBrush(Colors.White) };
                            Canvas.SetLeft(tbTime2, left); Canvas.SetTop(tbTime2, top + fontSize + spacing); textCanvas.Children.Add(tbTime2);

                            var tbUp = new TextBlock { Text = string.Format(CultureInfo.InvariantCulture, "▲ {0}", upCount), FontSize = smallFont, Foreground = new SolidColorBrush(Colors.White) };
                            Canvas.SetLeft(tbUp, left); Canvas.SetTop(tbUp, top + (fontSize + spacing) * 2); textCanvas.Children.Add(tbUp);

                            var tbDown = new TextBlock { Text = string.Format(CultureInfo.InvariantCulture, "▼ {0}", downCount), FontSize = smallFont, Foreground = new SolidColorBrush(Colors.White) };
                            Canvas.SetLeft(tbDown, left); Canvas.SetTop(tbDown, top + (fontSize + spacing) * 3); textCanvas.Children.Add(tbDown);
                        }
                        else
                        {
                            // no sections: show recording duration instead of the middle time to avoid duplication
                            var tbRec = new TextBlock { Text = recordingDurationText, FontSize = fontSize, Foreground = new SolidColorBrush(Colors.White) };
                            Canvas.SetLeft(tbRec, left); Canvas.SetTop(tbRec, top + fontSize + spacing); textCanvas.Children.Add(tbRec);
                        }

                        if (!string.IsNullOrWhiteSpace(statusText))
                        {
                            var tbStatus = new TextBlock
                            {
                                Text = statusText,
                                FontSize = 24.0,
                                FontWeight = FontWeights.Bold,
                                Foreground = new SolidColorBrush(Colors.White)
                            };
                            tbStatus.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                            Canvas.SetLeft(tbStatus, Math.Max(6.0, tileWidth - tbStatus.DesiredSize.Width - 8.0));
                            Canvas.SetTop(tbStatus, 6.0);
                            textCanvas.Children.Add(tbStatus);
                        }

                        textCanvas.Measure(new Size(tileWidth, tileHeight));
                        textCanvas.Arrange(new Rect(0, 0, tileWidth, tileHeight));

                        var textWb = new WriteableBitmap(tileWidth, tileHeight);
                        textWb.Render(textCanvas, null);
                        textWb.Invalidate();

                        // Blit the rendered text bitmap onto the main bitmap
                        wb.Blit(new Point(0, 0), textWb, new Rect(0, 0, tileWidth, tileHeight), Colors.White, WriteableBitmapExtensions.BlendMode.Alpha);
                    }
                    catch (Exception ex)
                    {
                        Debug.WriteLine("RenderLiveTileImage: text render/blit failed: " + ex.Message);
                    }
                }

                // Save to isolated storage with cache-busting
                using (var iso = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!iso.DirectoryExists("Shared")) iso.CreateDirectory("Shared");
                    if (!iso.DirectoryExists("Shared/ShellContent")) iso.CreateDirectory("Shared/ShellContent");

                    string timestamp = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
                    string path = "Shared/ShellContent/LiveTile_" + timestamp + ".png";

                    // Delete old tiles
                    try
                    {
                        var oldFiles = iso.GetFileNames("Shared/ShellContent/LiveTile_*.png");
                        foreach (var oldFile in oldFiles)
                        {
                            iso.DeleteFile("Shared/ShellContent/" + oldFile);
                        }
                    }
                    catch { }

                    using (var stream = iso.CreateFile(path))
                    {
                        wb.SaveJpeg(stream, tileWidth, tileHeight, 0, 100);
                    }

                    var primary = ShellTile.ActiveTiles.FirstOrDefault();
                    if (primary != null)
                    {
                        var data = new StandardTileData
                        {
                            BackgroundImage = new Uri("isostore:/Shared/ShellContent/LiveTile_" + timestamp + ".png", UriKind.Absolute),
                            Count = 0
                        };
                        try { primary.Update(data); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("RenderLiveTileImage error: " + ex.Message);
            }
        }

        private void NotifyPropertyChanged(String propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (null != handler)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        private WriteableBitmap TryLoadMiiBitmap()
        {
            try
            {
                var assembly = typeof(MainViewModel).Assembly;
                var resourceName = assembly.GetManifestResourceNames()
                    .FirstOrDefault(name => name.EndsWith("Resources.Mii.png", StringComparison.OrdinalIgnoreCase) ||
                                            name.EndsWith("Resources/Mii.png", StringComparison.OrdinalIgnoreCase) ||
                                            name.EndsWith("Mii.png", StringComparison.OrdinalIgnoreCase));

                if (string.IsNullOrWhiteSpace(resourceName))
                {
                    Debug.WriteLine("TryLoadMiiBitmap: embedded resource not found. Available: " + string.Join(", ", assembly.GetManifestResourceNames()));
                    return null;
                }

                using (var stream = assembly.GetManifestResourceStream(resourceName))
                {
                    if (stream == null)
                    {
                        Debug.WriteLine("TryLoadMiiBitmap: GetManifestResourceStream returned null for " + resourceName);
                        return null;
                    }

                    var bmp = new BitmapImage();
                    bmp.SetSource(stream);
                    return new WriteableBitmap(bmp);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("TryLoadMiiBitmap failed: " + ex.Message);
                return null;
            }
        }
    }
}




