using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.IsolatedStorage;
using System.Threading;
using Windows.Devices.Sensors;

namespace GpxSkiTracker.Accel
{
    // Streams accelerometer and gyroscope readings (event driven, up to 50 Hz) into a binary log in isolated storage.
    // Usage: Prepare() -> set the accelerometer's ReportInterval to DesiredReportIntervalMs -> Start(sensor) ... Stop().
    public sealed class AccelerometerRecorder
    {
        public const string CurrentLogFileName = "gps-session" + AccelLogFormat.FileExtension;

        private const int FlushIntervalMs = 1000;

        private readonly string fileName;
        private readonly object fileLock = new object();
        private AccelSettings settings;
        private AccelLogHeader existingHeader;
        private Accelerometer sensor;
        private Gyrometer gyro;
        private AccelPipeline pipeline;
        private IsolatedStorageFile store;
        private IsolatedStorageFileStream stream;
        private Timer flushTimer;
        private bool running;
        private DateTime startedUtc;

        public AccelerometerRecorder(string fileName)
        {
            this.fileName = fileName;
        }

        // Report interval the sensors should be set to; valid after Prepare().
        public uint DesiredReportIntervalMs { get; private set; }

        // Decides which settings apply. A valid log left by the current recording (pause, restart) is continued and keeps
        // the settings it was started with; a finished recording's log is moved away, so otherwise a new one starts.
        public void Prepare(AccelSettings requested)
        {
            settings = requested.Clone();
            settings.Normalize();
            existingHeader = ReadExistingHeader();

            var inputHz = existingHeader != null && existingHeader.InputRateHz > 0 ? existingHeader.InputRateHz : settings.InputRateHz;
            DesiredReportIntervalMs = (uint)Math.Round(1000.0 / inputHz);
        }

        public void Start(Accelerometer accelerometer)
        {
            if (running || accelerometer == null || settings == null)
            {
                return;
            }

            try
            {
                var reportIntervalMs = (int)accelerometer.ReportInterval;
                if (reportIntervalMs <= 0)
                {
                    reportIntervalMs = (int)DesiredReportIntervalMs;
                }

                var wantGyro = existingHeader != null ? existingHeader.HasGyro : settings.RecordGyro;
                var gyroIntervalMs = 0;
                if (wantGyro)
                {
                    gyro = Gyrometer.GetDefault();
                    if (gyro != null)
                    {
                        gyro.ReportInterval = Math.Max(gyro.MinimumReportInterval, DesiredReportIntervalMs);
                        gyroIntervalMs = (int)gyro.ReportInterval;
                        if (gyroIntervalMs <= 0)
                        {
                            gyroIntervalMs = (int)DesiredReportIntervalMs;
                        }
                    }
                }

                store = IsolatedStorageFile.GetUserStoreForApplication();
                AccelLogHeader header;
                if (existingHeader != null)
                {
                    header = existingHeader;
                    stream = OpenForAppend(header);
                }
                else
                {
                    header = AccelLogFormat.CreateHeader(settings, DateTime.UtcNow.Ticks, (int)accelerometer.MinimumReportInterval, reportIntervalMs,
                        gyro != null, gyroIntervalMs);
                    stream = new IsolatedStorageFileStream(fileName, FileMode.Create, FileAccess.Write, store);
                    var headerBytes = AccelLogFormat.BuildHeader(header);
                    stream.Write(headerBytes, 0, headerBytes.Length);
                    stream.Flush();
                }

                // A log continued without a gyroscope keeps its gyroscope columns, filled with "missing".
                pipeline = new AccelPipeline(header, reportIntervalMs, gyroIntervalMs > 0 ? gyroIntervalMs : reportIntervalMs);
                sensor = accelerometer;
                running = true;
                startedUtc = DateTime.UtcNow;
                sensor.ReadingChanged += Sensor_ReadingChanged;
                if (gyro != null && header.HasGyro)
                {
                    gyro.ReadingChanged += Gyro_ReadingChanged;
                }

                flushTimer = new Timer(FlushTimer_Tick, null, FlushIntervalMs, FlushIntervalMs);

                Debug.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "AccelerometerRecorder: started, sensor {0} ms (min {1} ms), gyro {2}, filter {3}, record rate {4} Hz, std {5}, append {6}",
                    reportIntervalMs, accelerometer.MinimumReportInterval, header.HasGyro ? gyroIntervalMs + " ms" : "off",
                    header.Filter, header.OutputRateHz, header.HasStdDev, existingHeader != null));
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelerometerRecorder.Start failed: " + ex.Message);
                Shutdown();
            }
        }

        public void Stop()
        {
            var readings = 0L;
            var records = 0L;
            var elapsed = TimeSpan.Zero;
            lock (fileLock)
            {
                if (!running && stream == null)
                {
                    return;
                }

                if (pipeline != null)
                {
                    pipeline.Complete();
                    readings = pipeline.ReadingCount;
                    records = pipeline.RecordCount;
                    elapsed = DateTime.UtcNow - startedUtc;
                }

                Shutdown();
            }

            Debug.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "AccelerometerRecorder: stopped, {0} readings in {1:0.0} s ({2:0.0} Hz), {3} records",
                readings, elapsed.TotalSeconds, elapsed.TotalSeconds > 0 ? readings / elapsed.TotalSeconds : 0, records));
        }

        private AccelLogHeader ReadExistingHeader()
        {
            try
            {
                using (var userStore = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!userStore.FileExists(fileName))
                    {
                        return null;
                    }

                    using (var file = new IsolatedStorageFileStream(fileName, FileMode.Open, FileAccess.Read, userStore))
                    {
                        var buffer = new byte[AccelLogFormat.HeaderSize];
                        var count = file.Read(buffer, 0, buffer.Length);
                        AccelLogHeader header;
                        return AccelLogFormat.TryParseHeader(buffer, count, out header) ? header : null;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelerometerRecorder: reading the existing log failed: " + ex.Message);
                return null;
            }
        }

        // Continues a log; a partial item left by a crash is cut off so new records stay aligned.
        private IsolatedStorageFileStream OpenForAppend(AccelLogHeader header)
        {
            var file = new IsolatedStorageFileStream(fileName, FileMode.Open, FileAccess.ReadWrite, store);
            var validLength = AccelLogFormat.FindValidLength(file, header);
            if (validLength != file.Length)
            {
                file.SetLength(validLength);
            }

            file.Seek(0, SeekOrigin.End);
            return file;
        }

        private void Sensor_ReadingChanged(Accelerometer sender, AccelerometerReadingChangedEventArgs args)
        {
            var activePipeline = pipeline;
            var reading = args.Reading;
            if (!running || activePipeline == null || reading == null)
            {
                return;
            }

            activePipeline.AddAccelerometer(reading.Timestamp.UtcTicks, reading.AccelerationX, reading.AccelerationY, reading.AccelerationZ);
        }

        private void Gyro_ReadingChanged(Gyrometer sender, GyrometerReadingChangedEventArgs args)
        {
            var activePipeline = pipeline;
            var reading = args.Reading;
            if (!running || activePipeline == null || reading == null)
            {
                return;
            }

            activePipeline.AddGyroscope(reading.Timestamp.UtcTicks, reading.AngularVelocityX, reading.AngularVelocityY, reading.AngularVelocityZ);
        }

        private void FlushTimer_Tick(object state)
        {
            lock (fileLock)
            {
                WritePending();
            }
        }

        // Caller holds fileLock. A failed write (e.g. storage full) ends the log; GPS recording is unaffected.
        private void WritePending()
        {
            if (stream == null || pipeline == null)
            {
                return;
            }

            try
            {
                var data = pipeline.TakePending();
                if (data != null)
                {
                    stream.Write(data, 0, data.Length);
                    stream.Flush();
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine("AccelerometerRecorder: write failed, log stopped: " + ex.Message);
                Shutdown();
            }
        }

        // Caller holds fileLock (or no other thread can reach the recorder).
        private void Shutdown()
        {
            running = false;

            if (sensor != null)
            {
                sensor.ReadingChanged -= Sensor_ReadingChanged;
                sensor = null;
            }

            if (gyro != null)
            {
                gyro.ReadingChanged -= Gyro_ReadingChanged;
                try
                {
                    gyro.ReportInterval = 0;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("AccelerometerRecorder: releasing the gyroscope failed: " + ex.Message);
                }

                gyro = null;
            }

            if (flushTimer != null)
            {
                flushTimer.Dispose();
                flushTimer = null;
            }

            if (stream != null)
            {
                try
                {
                    var data = pipeline != null ? pipeline.TakePending() : null;
                    if (data != null)
                    {
                        stream.Write(data, 0, data.Length);
                    }

                    stream.Flush();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine("AccelerometerRecorder: final flush failed: " + ex.Message);
                }

                stream.Dispose();
                stream = null;
            }

            if (store != null)
            {
                store.Dispose();
                store = null;
            }

            pipeline = null;
        }
    }
}
