using System;
using System.Globalization;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Geolocation;
using Windows.Devices.Sensors;
using Windows.Foundation;
using Windows.Storage;
using Windows.System.Threading;

namespace BgTasks
{
    // Logs GPS fixes and accelerometer readings of one process to LocalFolder\<source>.log, plus a heartbeat line every second.
    // The log is the experiment's result: a process that gets suspended stops writing, which shows up as a gap in the heartbeat.
    //
    //   <utc time> T gps=<fixes so far> acc=<readings so far>     heartbeat, 1 Hz
    //   <utc time> G <lat> <lon> accuracy=<m> speed=<m/s>         one GPS fix
    //   <utc time> N <text>                                       note (start, stop, status changes, lifecycle)
    public sealed class SensorLogger
    {
        private const string TimeFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

        private readonly string _source;
        private readonly object _gate = new object();
        private readonly StringBuilder _buffer = new StringBuilder();
        private Geolocator _geolocator;
        private Accelerometer _accelerometer;
        private ThreadPoolTimer _tickTimer;
        private ThreadPoolTimer _flushTimer;
        private Task _fileReady;
        private StorageFile _file;
        private int _flushing;
        private long _gpsCount;
        private long _accCount;
        private bool _running;

        public SensorLogger(string source)
        {
            _source = source;
        }

        public void Start()
        {
            lock (_gate)
            {
                if (_running)
                {
                    return;
                }

                _running = true;
            }

            _fileReady = OpenFileAsync();
            Note("start");

            try
            {
                _geolocator = new Geolocator { DesiredAccuracy = PositionAccuracy.High, ReportInterval = 1000 };
                _geolocator.StatusChanged += Geolocator_StatusChanged;
                _geolocator.PositionChanged += Geolocator_PositionChanged;
            }
            catch (Exception ex)
            {
                Note("geolocator failed: " + ex.Message);
            }

            try
            {
                _accelerometer = Accelerometer.GetDefault();
                if (_accelerometer == null)
                {
                    Note("no accelerometer");
                }
                else
                {
                    _accelerometer.ReportInterval = Math.Max(_accelerometer.MinimumReportInterval, 20u);
                    Note("accelerometer interval " + _accelerometer.ReportInterval + " ms (min " + _accelerometer.MinimumReportInterval + ")");
                    _accelerometer.ReadingChanged += Accelerometer_ReadingChanged;
                }
            }
            catch (Exception ex)
            {
                Note("accelerometer failed: " + ex.Message);
            }

            _tickTimer = ThreadPoolTimer.CreatePeriodicTimer(t => Tick(), TimeSpan.FromSeconds(1));
            _flushTimer = ThreadPoolTimer.CreatePeriodicTimer(t => Flush(), TimeSpan.FromSeconds(2));
        }

        public IAsyncAction StopAsync()
        {
            return StopCoreAsync().AsAsyncAction();
        }

        public IAsyncAction FlushAsync()
        {
            return FlushCoreAsync().AsAsyncAction();
        }

        public void Note(string text)
        {
            Append("N", text);
        }

        private async Task StopCoreAsync()
        {
            lock (_gate)
            {
                if (!_running)
                {
                    return;
                }

                _running = false;
            }

            if (_tickTimer != null)
            {
                _tickTimer.Cancel();
                _tickTimer = null;
            }

            if (_flushTimer != null)
            {
                _flushTimer.Cancel();
                _flushTimer = null;
            }

            if (_geolocator != null)
            {
                _geolocator.PositionChanged -= Geolocator_PositionChanged;
                _geolocator.StatusChanged -= Geolocator_StatusChanged;
                _geolocator = null;
            }

            if (_accelerometer != null)
            {
                _accelerometer.ReadingChanged -= Accelerometer_ReadingChanged;
                try
                {
                    _accelerometer.ReportInterval = 0;
                }
                catch (Exception)
                {
                }

                _accelerometer = null;
            }

            Note("stop");
            await FlushCoreAsync();
        }

        private async Task OpenFileAsync()
        {
            _file = await ApplicationData.Current.LocalFolder.CreateFileAsync(_source + ".log", CreationCollisionOption.OpenIfExists);
        }

        private void Geolocator_StatusChanged(Geolocator sender, StatusChangedEventArgs args)
        {
            Note("gps status " + args.Status);
        }

        private void Geolocator_PositionChanged(Geolocator sender, PositionChangedEventArgs args)
        {
            Interlocked.Increment(ref _gpsCount);
            var c = args.Position.Coordinate;
            var p = c.Point.Position;
            Append("G", string.Format(CultureInfo.InvariantCulture, "{0:0.000000} {1:0.000000} accuracy={2:0} speed={3}",
                p.Latitude, p.Longitude, c.Accuracy, c.Speed.HasValue ? c.Speed.Value.ToString("0.0", CultureInfo.InvariantCulture) : "-"));
        }

        private void Accelerometer_ReadingChanged(Accelerometer sender, AccelerometerReadingChangedEventArgs args)
        {
            Interlocked.Increment(ref _accCount);
        }

        private void Tick()
        {
            Append("T", "gps=" + Interlocked.Read(ref _gpsCount) + " acc=" + Interlocked.Read(ref _accCount));
        }

        private void Append(string kind, string text)
        {
            var line = DateTime.UtcNow.ToString(TimeFormat, CultureInfo.InvariantCulture) + " " + kind + " " + text + "\n";
            lock (_gate)
            {
                _buffer.Append(line);
            }
        }

        private async void Flush()
        {
            try
            {
                await FlushCoreAsync();
            }
            catch (Exception)
            {
            }
        }

        private async Task FlushCoreAsync()
        {
            if (_fileReady == null || Interlocked.Exchange(ref _flushing, 1) == 1)
            {
                return;
            }

            try
            {
                await _fileReady;
                string text;
                lock (_gate)
                {
                    text = _buffer.ToString();
                    _buffer.Clear();
                }

                if (text.Length > 0)
                {
                    await FileIO.AppendTextAsync(_file, text);
                }
            }
            finally
            {
                Interlocked.Exchange(ref _flushing, 0);
            }
        }
    }
}
