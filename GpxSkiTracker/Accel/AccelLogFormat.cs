using System;
using System.Collections.Generic;
using System.IO;

namespace GpxSkiTracker.Accel
{
    // Binary motion log ("*.acclog"), all values little-endian.
    //
    // Header, 32 bytes:
    //    0  char[4]  magic "ACCL"
    //    4  uint8    version (2)
    //    5  uint8    flags: bit 0 = records carry the per-axis standard deviation, bit 1 = records carry the gyroscope
    //    6  uint16   header size in bytes (32)
    //    8  int64    base time in UTC ticks; all times in the log are milliseconds since this instant
    //   16  uint16   accelerometer rate in 1/100 Hz (from the report interval actually in use)
    //   18  uint16   record rate in 1/100 Hz
    //   20  uint8    filter: 0 = none (raw readings), 1 = box, 2 = triangular
    //   21  uint8    reserved
    //   22  uint16   accelerometer units per g (a stored 5000 means 1 g)
    //   24  uint16   accelerometer minimum report interval, ms
    //   26  uint16   accelerometer report interval in use, ms
    //   28  uint16   gyroscope units per degree/second (16), 0 without gyroscope
    //   30  uint16   gyroscope report interval in use, ms, 0 without gyroscope
    //
    // After the header the file is a stream of two kinds of items:
    //   sync    0xFF, int32 time        sets the current time (5 bytes)
    //   record  uint8 delta, payload    time = current time + delta, which becomes the current time again
    //
    // A sync item is written before the first record, whenever more than 254 ms passed since the previous record
    // and at least every 250 records, so a reader can pick up the time anywhere and a gap never needs a wider delta.
    //
    // Record payload (record size = 1 + payload):
    //   int16   accelerometer mean X, Y, Z
    //   uint16  accelerometer std X, Y, Z          (std flag)
    //   int16   gyroscope mean X, Y, Z             (gyro flag)
    //   uint16  gyroscope std X, Y, Z              (gyro and std flags)
    // A missing value is stored as int16 -32768, or uint16 65535 for a std.
    //
    // Whole items are appended, so a log cut short by a crash is still readable up to its last full item.
    public static class AccelLogFormat
    {
        public const string FileExtension = ".acclog";
        public const int HeaderSize = 32;
        public const byte Version = 2;
        public const int UnitsPerG = 5000;
        public const int GyroUnitsPerDegreePerSecond = 16;
        public const byte SyncMarker = 0xFF;
        public const int SyncSize = 5;
        public const int MaxDelta = 254;
        public const int SyncEveryRecords = 250;
        public const int MaxRecordSize = 25;

        private const byte FlagStdDev = 1;
        private const byte FlagGyro = 2;

        public static int RecordSize(bool hasStdDev, bool hasGyro)
        {
            var payload = 6;
            if (hasStdDev)
            {
                payload += 6;
            }

            if (hasGyro)
            {
                payload += hasStdDev ? 12 : 6;
            }

            return 1 + payload;
        }

        public static AccelLogHeader CreateHeader(AccelSettings settings, long baseUtcTicks, int sensorMinIntervalMs, int sensorReportIntervalMs,
            bool gyroAvailable, int gyroReportIntervalMs)
        {
            var inputHz = sensorReportIntervalMs > 0 ? 1000.0 / sensorReportIntervalMs : settings.InputRateHz;

            // The phone may not manage the requested rate; only decimate when the output period still spans several readings.
            var decimate = !settings.IsRaw && settings.OutputPeriodMs >= (1000.0 / inputHz) * 1.5;
            var gyro = settings.RecordGyro && gyroAvailable && gyroReportIntervalMs > 0
                && (!decimate || settings.OutputPeriodMs >= gyroReportIntervalMs * 1.5);

            return new AccelLogHeader
            {
                BaseUtcTicks = baseUtcTicks,
                InputRateHz = inputHz,
                OutputRateHz = decimate ? settings.OutputRateHz : inputHz,
                Filter = decimate ? settings.Filter : AccelFilter.None,
                HasStdDev = decimate && settings.StoreStdDev,
                HasGyro = gyro,
                UnitsPerG = UnitsPerG,
                GyroUnitsPerDegreePerSecond = gyro ? GyroUnitsPerDegreePerSecond : 0,
                SensorMinIntervalMs = sensorMinIntervalMs,
                SensorReportIntervalMs = sensorReportIntervalMs,
                GyroReportIntervalMs = gyro ? gyroReportIntervalMs : 0
            };
        }

        public static byte[] BuildHeader(AccelLogHeader header)
        {
            var buffer = new byte[HeaderSize];
            buffer[0] = (byte)'A';
            buffer[1] = (byte)'C';
            buffer[2] = (byte)'C';
            buffer[3] = (byte)'L';
            buffer[4] = Version;
            buffer[5] = (byte)((header.HasStdDev ? FlagStdDev : 0) | (header.HasGyro ? FlagGyro : 0));
            PutUInt16(buffer, 6, HeaderSize);
            PutInt64(buffer, 8, header.BaseUtcTicks);
            PutUInt16(buffer, 16, ToCentiHz(header.InputRateHz));
            PutUInt16(buffer, 18, ToCentiHz(header.OutputRateHz));
            buffer[20] = (byte)header.Filter;
            PutUInt16(buffer, 22, (ushort)header.UnitsPerG);
            PutUInt16(buffer, 24, ClampUInt16(header.SensorMinIntervalMs));
            PutUInt16(buffer, 26, ClampUInt16(header.SensorReportIntervalMs));
            PutUInt16(buffer, 28, ClampUInt16(header.GyroUnitsPerDegreePerSecond));
            PutUInt16(buffer, 30, ClampUInt16(header.GyroReportIntervalMs));
            return buffer;
        }

        public static bool TryParseHeader(byte[] buffer, int count, out AccelLogHeader header)
        {
            header = null;
            if (buffer == null || count < HeaderSize)
            {
                return false;
            }

            if (buffer[0] != 'A' || buffer[1] != 'C' || buffer[2] != 'C' || buffer[3] != 'L' || buffer[4] != Version)
            {
                return false;
            }

            if (GetUInt16(buffer, 6) != HeaderSize)
            {
                return false;
            }

            var unitsPerG = GetUInt16(buffer, 22);
            var hasGyro = (buffer[5] & FlagGyro) != 0;
            var gyroUnits = GetUInt16(buffer, 28);
            if (unitsPerG == 0 || (hasGyro && gyroUnits == 0))
            {
                return false;
            }

            header = new AccelLogHeader
            {
                BaseUtcTicks = GetInt64(buffer, 8),
                HasStdDev = (buffer[5] & FlagStdDev) != 0,
                HasGyro = hasGyro,
                InputRateHz = GetUInt16(buffer, 16) / 100.0,
                OutputRateHz = GetUInt16(buffer, 18) / 100.0,
                Filter = (AccelFilter)buffer[20],
                UnitsPerG = unitsPerG,
                SensorMinIntervalMs = GetUInt16(buffer, 24),
                SensorReportIntervalMs = GetUInt16(buffer, 26),
                GyroUnitsPerDegreePerSecond = gyroUnits,
                GyroReportIntervalMs = GetUInt16(buffer, 30)
            };
            return true;
        }

        public static int WriteSync(byte[] buffer, int offset, int timeMs)
        {
            buffer[offset] = SyncMarker;
            PutInt32(buffer, offset + 1, timeMs);
            return SyncSize;
        }

        // Writes the record for `delta` ms after the current time (0..MaxDelta); returns its size.
        public static int WriteRecord(byte[] buffer, int offset, int delta, AccelLogRecord record, AccelLogHeader header)
        {
            var start = offset;
            buffer[offset++] = (byte)delta;
            offset = PutTriple(buffer, offset, record.X, record.Y, record.Z, header.UnitsPerG);
            if (header.HasStdDev)
            {
                offset = PutUnsignedTriple(buffer, offset, record.StdX, record.StdY, record.StdZ, header.UnitsPerG);
            }

            if (header.HasGyro)
            {
                offset = PutTriple(buffer, offset, record.GyroX, record.GyroY, record.GyroZ, header.GyroUnitsPerDegreePerSecond);
                if (header.HasStdDev)
                {
                    offset = PutUnsignedTriple(buffer, offset, record.GyroStdX, record.GyroStdY, record.GyroStdZ, header.GyroUnitsPerDegreePerSecond);
                }
            }

            return offset - start;
        }

        // Reads every complete item of a log; a trailing partial item is ignored.
        public static List<AccelLogRecord> ReadRecords(byte[] file, AccelLogHeader header)
        {
            var records = new List<AccelLogRecord>();
            var recordSize = header.RecordSize;
            var accelScale = 1.0 / header.UnitsPerG;
            var gyroScale = header.HasGyro ? 1.0 / header.GyroUnitsPerDegreePerSecond : 0;
            var time = 0;
            var position = HeaderSize;

            while (position < file.Length)
            {
                if (file[position] == SyncMarker)
                {
                    if (position + SyncSize > file.Length)
                    {
                        break;
                    }

                    time = GetInt32(file, position + 1);
                    position += SyncSize;
                    continue;
                }

                if (position + recordSize > file.Length)
                {
                    break;
                }

                time += file[position];
                var offset = position + 1;
                var record = new AccelLogRecord { TimeMs = time };
                record.X = GetValue(file, offset, accelScale);
                record.Y = GetValue(file, offset + 2, accelScale);
                record.Z = GetValue(file, offset + 4, accelScale);
                offset += 6;

                if (header.HasStdDev)
                {
                    record.StdX = GetUnsignedValue(file, offset, accelScale);
                    record.StdY = GetUnsignedValue(file, offset + 2, accelScale);
                    record.StdZ = GetUnsignedValue(file, offset + 4, accelScale);
                    offset += 6;
                }

                if (header.HasGyro)
                {
                    record.GyroX = GetValue(file, offset, gyroScale);
                    record.GyroY = GetValue(file, offset + 2, gyroScale);
                    record.GyroZ = GetValue(file, offset + 4, gyroScale);
                    offset += 6;
                    if (header.HasStdDev)
                    {
                        record.GyroStdX = GetUnsignedValue(file, offset, gyroScale);
                        record.GyroStdY = GetUnsignedValue(file, offset + 2, gyroScale);
                        record.GyroStdZ = GetUnsignedValue(file, offset + 4, gyroScale);
                    }
                }

                records.Add(record);
                position += recordSize;
            }

            return records;
        }

        // Length of the file up to its last complete item, so a crash-damaged tail can be cut off before appending.
        public static long FindValidLength(Stream stream, AccelLogHeader header)
        {
            var recordSize = header.RecordSize;
            var buffer = new byte[65536];
            long position = HeaderSize;
            while (true)
            {
                stream.Position = position;
                var count = stream.Read(buffer, 0, buffer.Length);
                var index = 0;
                while (index < count)
                {
                    var size = buffer[index] == SyncMarker ? SyncSize : recordSize;
                    if (index + size > count)
                    {
                        break;
                    }

                    index += size;
                }

                if (index == 0)
                {
                    return position;
                }

                position += index;
            }
        }

        private static int PutTriple(byte[] buffer, int offset, double a, double b, double c, int unitsPerValue)
        {
            PutInt16(buffer, offset, ToUnits(a, unitsPerValue));
            PutInt16(buffer, offset + 2, ToUnits(b, unitsPerValue));
            PutInt16(buffer, offset + 4, ToUnits(c, unitsPerValue));
            return offset + 6;
        }

        private static int PutUnsignedTriple(byte[] buffer, int offset, double a, double b, double c, int unitsPerValue)
        {
            PutUInt16(buffer, offset, ToUnsignedUnits(a, unitsPerValue));
            PutUInt16(buffer, offset + 2, ToUnsignedUnits(b, unitsPerValue));
            PutUInt16(buffer, offset + 4, ToUnsignedUnits(c, unitsPerValue));
            return offset + 6;
        }

        // short.MinValue is reserved for "missing".
        private static short ToUnits(double value, int unitsPerValue)
        {
            if (double.IsNaN(value))
            {
                return short.MinValue;
            }

            return (short)Math.Max(-short.MaxValue, Math.Min(short.MaxValue, Math.Round(value * unitsPerValue)));
        }

        private static ushort ToUnsignedUnits(double value, int unitsPerValue)
        {
            if (double.IsNaN(value))
            {
                return ushort.MaxValue;
            }

            return (ushort)Math.Max(0, Math.Min(ushort.MaxValue - 1, Math.Round(value * unitsPerValue)));
        }

        private static double GetValue(byte[] buffer, int offset, double scale)
        {
            var raw = GetInt16(buffer, offset);
            return raw == short.MinValue ? double.NaN : raw * scale;
        }

        private static double GetUnsignedValue(byte[] buffer, int offset, double scale)
        {
            var raw = GetUInt16(buffer, offset);
            return raw == ushort.MaxValue ? double.NaN : raw * scale;
        }

        private static ushort ToCentiHz(double hz)
        {
            return ClampUInt16((int)Math.Round(hz * 100.0));
        }

        private static ushort ClampUInt16(int value)
        {
            return (ushort)Math.Max(0, Math.Min(ushort.MaxValue, value));
        }

        private static void PutInt16(byte[] buffer, int offset, short value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static void PutUInt16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static void PutInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static void PutInt64(byte[] buffer, int offset, long value)
        {
            for (var i = 0; i < 8; i++)
            {
                buffer[offset + i] = (byte)(value >> (8 * i));
            }
        }

        private static short GetInt16(byte[] buffer, int offset)
        {
            return (short)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static ushort GetUInt16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static int GetInt32(byte[] buffer, int offset)
        {
            return buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24);
        }

        private static long GetInt64(byte[] buffer, int offset)
        {
            long value = 0;
            for (var i = 0; i < 8; i++)
            {
                value |= (long)buffer[offset + i] << (8 * i);
            }

            return value;
        }
    }

    public sealed class AccelLogHeader
    {
        public long BaseUtcTicks { get; set; }

        public double InputRateHz { get; set; }

        public double OutputRateHz { get; set; }

        public AccelFilter Filter { get; set; }

        public bool HasStdDev { get; set; }

        public bool HasGyro { get; set; }

        public int UnitsPerG { get; set; }

        public int GyroUnitsPerDegreePerSecond { get; set; }

        public int SensorMinIntervalMs { get; set; }

        public int SensorReportIntervalMs { get; set; }

        public int GyroReportIntervalMs { get; set; }

        public int RecordSize
        {
            get { return AccelLogFormat.RecordSize(HasStdDev, HasGyro); }
        }
    }

    // One logged moment. Accelerometer values are in g, gyroscope values in degrees/second; NaN means missing.
    public sealed class AccelLogRecord
    {
        public AccelLogRecord()
        {
            GyroX = GyroY = GyroZ = double.NaN;
            GyroStdX = GyroStdY = GyroStdZ = double.NaN;
        }

        public int TimeMs { get; set; }

        public double X { get; set; }

        public double Y { get; set; }

        public double Z { get; set; }

        public double StdX { get; set; }

        public double StdY { get; set; }

        public double StdZ { get; set; }

        public double GyroX { get; set; }

        public double GyroY { get; set; }

        public double GyroZ { get; set; }

        public double GyroStdX { get; set; }

        public double GyroStdY { get; set; }

        public double GyroStdZ { get; set; }
    }
}
