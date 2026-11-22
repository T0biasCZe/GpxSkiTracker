using System;
using System.Collections.Generic;

namespace GpxSkiTracker.Accel
{
    // Turns accelerometer and gyroscope readings into encoded log records. The two sensors deliver on their own threads
    // and the file writer drains the bytes from a third, so everything sits behind a single lock.
    public sealed class AccelPipeline
    {
        // How long a raw accelerometer reading may reuse the last gyroscope reading, ms.
        private const double RawGyroMaxAgeMs = 100;

        // A block waits for its gyroscope partner at most this many output periods.
        private const int GyroGracePeriods = 5;

        private readonly object sync = new object();
        private readonly AccelLogHeader header;
        private readonly long baseUtcTicks;
        private readonly double periodMs;
        private readonly AccelDownsampler accelDownsampler;
        private readonly AccelDownsampler gyroDownsampler;
        private readonly List<AccelBlock> blocks = new List<AccelBlock>();
        private readonly Queue<AccelBlock> accelQueue = new Queue<AccelBlock>();
        private readonly Dictionary<int, AccelBlock> gyroBlocks = new Dictionary<int, AccelBlock>();
        private byte[] pending = new byte[1024];
        private int pendingLength;
        private double lastAccelMs = double.NegativeInfinity;
        private double lastGyroMs = double.NegativeInfinity;
        private int lastRawTimeMs = int.MinValue;
        private double rawGyroX;
        private double rawGyroY;
        private double rawGyroZ;
        private int lastWrittenMs;
        private bool needSync = true;
        private int recordsSinceSync;
        private long readingCount;
        private long recordCount;

        public AccelPipeline(AccelLogHeader header, double accelIntervalMs, double gyroIntervalMs)
        {
            this.header = header;
            baseUtcTicks = header.BaseUtcTicks;
            if (header.Filter != AccelFilter.None)
            {
                periodMs = 1000.0 / header.OutputRateHz;
                accelDownsampler = new AccelDownsampler(periodMs, accelIntervalMs, header.Filter);
                if (header.HasGyro)
                {
                    gyroDownsampler = new AccelDownsampler(periodMs, gyroIntervalMs, header.Filter);
                }
            }
        }

        public long ReadingCount
        {
            get { lock (sync) { return readingCount; } }
        }

        public long RecordCount
        {
            get { lock (sync) { return recordCount; } }
        }

        // Accelerometer reading in g.
        public void AddAccelerometer(long utcTicks, double x, double y, double z)
        {
            lock (sync)
            {
                var timeMs = ToMs(utcTicks);
                if (timeMs <= lastAccelMs)
                {
                    return;
                }

                lastAccelMs = timeMs;
                readingCount++;

                if (accelDownsampler == null)
                {
                    var rawTimeMs = (int)Math.Round(timeMs);
                    if (rawTimeMs > lastRawTimeMs)
                    {
                        lastRawTimeMs = rawTimeMs;
                        var record = new AccelLogRecord { TimeMs = rawTimeMs, X = x, Y = y, Z = z };
                        if (header.HasGyro && timeMs - lastGyroMs <= RawGyroMaxAgeMs)
                        {
                            record.GyroX = rawGyroX;
                            record.GyroY = rawGyroY;
                            record.GyroZ = rawGyroZ;
                        }

                        Write(record);
                    }

                    return;
                }

                blocks.Clear();
                accelDownsampler.Add(timeMs, x, y, z, blocks);
                foreach (var block in blocks)
                {
                    accelQueue.Enqueue(block);
                }

                Drain(false);
            }
        }

        // Gyroscope reading in degrees/second.
        public void AddGyroscope(long utcTicks, double x, double y, double z)
        {
            lock (sync)
            {
                if (!header.HasGyro)
                {
                    return;
                }

                var timeMs = ToMs(utcTicks);
                if (timeMs <= lastGyroMs)
                {
                    return;
                }

                lastGyroMs = timeMs;

                if (gyroDownsampler == null)
                {
                    rawGyroX = x;
                    rawGyroY = y;
                    rawGyroZ = z;
                    return;
                }

                blocks.Clear();
                gyroDownsampler.Add(timeMs, x, y, z, blocks);
                foreach (var block in blocks)
                {
                    gyroBlocks[(int)Math.Round(block.TimeMs)] = block;
                }

                Drain(false);
            }
        }

        // Writes out what is still waiting for a gyroscope partner; call when the recording stops.
        public void Complete()
        {
            lock (sync)
            {
                Drain(true);
            }
        }

        // Returns the bytes encoded since the last call, or null when there are none.
        public byte[] TakePending()
        {
            lock (sync)
            {
                if (pendingLength == 0)
                {
                    return null;
                }

                var data = new byte[pendingLength];
                Buffer.BlockCopy(pending, 0, data, 0, pendingLength);
                pendingLength = 0;
                return data;
            }
        }

        private double ToMs(long utcTicks)
        {
            return (utcTicks - baseUtcTicks) / (double)TimeSpan.TicksPerMillisecond;
        }

        // An accelerometer block is written once the gyroscope has moved past it (or clearly stalled).
        private void Drain(bool all)
        {
            while (accelQueue.Count > 0)
            {
                var accel = accelQueue.Peek();
                if (!all && header.HasGyro)
                {
                    var ready = lastGyroMs >= accel.TimeMs + periodMs || lastAccelMs >= accel.TimeMs + GyroGracePeriods * periodMs;
                    if (!ready)
                    {
                        break;
                    }
                }

                accelQueue.Dequeue();
                var key = (int)Math.Round(accel.TimeMs);
                AccelBlock gyro;
                if (header.HasGyro && gyroBlocks.TryGetValue(key, out gyro))
                {
                    gyroBlocks.Remove(key);
                }
                else
                {
                    gyro = null;
                }

                var record = new AccelLogRecord
                {
                    TimeMs = key,
                    X = accel.MeanX,
                    Y = accel.MeanY,
                    Z = accel.MeanZ,
                    StdX = accel.StdX,
                    StdY = accel.StdY,
                    StdZ = accel.StdZ
                };

                if (gyro != null)
                {
                    record.GyroX = gyro.MeanX;
                    record.GyroY = gyro.MeanY;
                    record.GyroZ = gyro.MeanZ;
                    record.GyroStdX = gyro.StdX;
                    record.GyroStdY = gyro.StdY;
                    record.GyroStdZ = gyro.StdZ;
                }

                Write(record);
            }

            if (gyroBlocks.Count > 0)
            {
                // Gyroscope blocks whose accelerometer partner was dropped (gap) would otherwise pile up.
                var limit = lastAccelMs - 10 * periodMs;
                List<int> stale = null;
                foreach (var key in gyroBlocks.Keys)
                {
                    if (key < limit)
                    {
                        (stale ?? (stale = new List<int>())).Add(key);
                    }
                }

                if (stale != null)
                {
                    foreach (var key in stale)
                    {
                        gyroBlocks.Remove(key);
                    }
                }
            }
        }

        private void Write(AccelLogRecord record)
        {
            if (pendingLength + AccelLogFormat.MaxRecordSize + AccelLogFormat.SyncSize > pending.Length)
            {
                Array.Resize(ref pending, pending.Length * 2);
            }

            var time = record.TimeMs;
            var delta = (long)time - lastWrittenMs;
            if (needSync || delta < 0 || delta > AccelLogFormat.MaxDelta || recordsSinceSync >= AccelLogFormat.SyncEveryRecords)
            {
                pendingLength += AccelLogFormat.WriteSync(pending, pendingLength, time);
                lastWrittenMs = time;
                needSync = false;
                recordsSinceSync = 0;
            }

            pendingLength += AccelLogFormat.WriteRecord(pending, pendingLength, time - lastWrittenMs, record, header);
            lastWrittenMs = time;
            recordsSinceSync++;
            recordCount++;
        }
    }
}
