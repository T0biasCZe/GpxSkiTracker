using System;

namespace GpxSkiTracker.Accel
{
    // Value range of a rendered graph, in g.
    public struct AccelGraphScale
    {
        public double Min;
        public double Max;
    }

    // Debug aid: keeps the last couple of minutes of accelerometer readings as per-50 ms min/max envelopes and draws
    // them into a pixel buffer (X red, Y green, Z blue). Readings arrive on a sensor thread, rendering runs on the UI thread.
    public sealed class AccelGraphBuffer
    {
        public const int BinMs = 50;

        public const int ColorX = unchecked((int)0xFFFF4040);
        public const int ColorY = unchecked((int)0xFF40E040);
        public const int ColorZ = unchecked((int)0xFF5080FF);

        private const int Background = unchecked((int)0xFF101010);
        private const int GridColor = unchecked((int)0xFF2C2C2C);
        private const int ZeroColor = unchecked((int)0xFF707070);

        private static readonly int[] AxisColors = { ColorX, ColorY, ColorZ };

        private readonly object sync = new object();
        private readonly int capacity;
        private readonly long[] binIndex;
        private readonly float[] binMin;
        private readonly float[] binMax;

        public AccelGraphBuffer(int capacityMs)
        {
            capacity = capacityMs / BinMs + 2;
            binIndex = new long[capacity];
            binMin = new float[capacity * 3];
            binMax = new float[capacity * 3];
            for (var i = 0; i < capacity; i++)
            {
                binIndex[i] = long.MinValue;
            }
        }

        // Reading in g at timeMs (any consistent clock, increasing).
        public void Add(long timeMs, double x, double y, double z)
        {
            var bin = timeMs / BinMs;
            var slot = (int)(bin % capacity);
            var offset = slot * 3;
            lock (sync)
            {
                if (binIndex[slot] != bin)
                {
                    binIndex[slot] = bin;
                    binMin[offset] = binMax[offset] = (float)x;
                    binMin[offset + 1] = binMax[offset + 1] = (float)y;
                    binMin[offset + 2] = binMax[offset + 2] = (float)z;
                    return;
                }

                Extend(offset, 0, x);
                Extend(offset, 1, y);
                Extend(offset, 2, z);
            }
        }

        // Draws the window [nowMs - windowMs, nowMs] into pixels (ARGB, row after row) and returns the value range shown.
        public AccelGraphScale Render(int[] pixels, int width, int height, long nowMs, int windowMs)
        {
            var hasData = new bool[width];
            var colMin = new double[width * 3];
            var colMax = new double[width * 3];
            var startMs = nowMs - windowMs;
            var msPerColumn = (double)windowMs / width;
            var low = double.MaxValue;
            var high = double.MinValue;

            lock (sync)
            {
                for (var c = 0; c < width; c++)
                {
                    var firstBin = (long)Math.Floor((startMs + c * msPerColumn) / BinMs);
                    var lastBin = (long)Math.Floor((startMs + (c + 1) * msPerColumn - 0.001) / BinMs);
                    for (var bin = firstBin; bin <= lastBin; bin++)
                    {
                        var slot = (int)(((bin % capacity) + capacity) % capacity);
                        if (binIndex[slot] != bin)
                        {
                            continue;
                        }

                        for (var axis = 0; axis < 3; axis++)
                        {
                            var lo = binMin[slot * 3 + axis];
                            var hi = binMax[slot * 3 + axis];
                            var index = c * 3 + axis;
                            if (!hasData[c])
                            {
                                colMin[index] = lo;
                                colMax[index] = hi;
                            }
                            else
                            {
                                colMin[index] = Math.Min(colMin[index], lo);
                                colMax[index] = Math.Max(colMax[index], hi);
                            }
                        }

                        hasData[c] = true;
                    }

                    if (hasData[c])
                    {
                        for (var axis = 0; axis < 3; axis++)
                        {
                            low = Math.Min(low, colMin[c * 3 + axis]);
                            high = Math.Max(high, colMax[c * 3 + axis]);
                        }
                    }
                }
            }

            var scale = ChooseScale(low, high);
            var span = scale.Max - scale.Min;
            for (var i = 0; i < width * height; i++)
            {
                pixels[i] = Background;
            }

            // Vertical lines every 10 s (fixed in time, so they travel with the curves).
            var firstTick = (startMs / 10000 + 1) * 10000;
            for (var t = firstTick; t <= nowMs; t += 10000)
            {
                var column = (int)((t - startMs) / msPerColumn);
                if (column >= 0 && column < width)
                {
                    for (var row = 0; row < height; row++)
                    {
                        pixels[row * width + column] = GridColor;
                    }
                }
            }

            // Horizontal lines at round values; 0 g is brighter.
            var step = NiceStep(span / 4);
            for (var value = Math.Ceiling(scale.Min / step) * step; value <= scale.Max; value += step)
            {
                var row = RowOf(value, scale, height);
                var color = Math.Abs(value) < step * 0.01 ? ZeroColor : GridColor;
                for (var column = 0; column < width; column++)
                {
                    pixels[row * width + column] = color;
                }
            }

            for (var axis = 0; axis < 3; axis++)
            {
                var color = AxisColors[axis];
                var previous = double.NaN;
                for (var c = 0; c < width; c++)
                {
                    if (!hasData[c])
                    {
                        previous = double.NaN;
                        continue;
                    }

                    var lo = colMin[c * 3 + axis];
                    var hi = colMax[c * 3 + axis];
                    var mid = (lo + hi) / 2;
                    if (!double.IsNaN(previous))
                    {
                        lo = Math.Min(lo, previous);
                        hi = Math.Max(hi, previous);
                    }

                    previous = mid;
                    var top = RowOf(hi, scale, height);
                    var bottom = RowOf(lo, scale, height);
                    for (var row = top; row <= bottom; row++)
                    {
                        pixels[row * width + c] = color;
                    }
                }
            }

            return scale;
        }

        private void Extend(int offset, int axis, double value)
        {
            var v = (float)value;
            if (v < binMin[offset + axis])
            {
                binMin[offset + axis] = v;
            }

            if (v > binMax[offset + axis])
            {
                binMax[offset + axis] = v;
            }
        }

        private static AccelGraphScale ChooseScale(double low, double high)
        {
            if (low > high)
            {
                return new AccelGraphScale { Min = -1, Max = 1 };
            }

            var span = Math.Max(high - low, 0.2);
            var centre = (high + low) / 2;
            var padded = span * 1.1;
            return new AccelGraphScale { Min = centre - padded / 2, Max = centre + padded / 2 };
        }

        private static double NiceStep(double raw)
        {
            var magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            var fraction = raw / magnitude;
            var factor = fraction < 1.5 ? 1 : fraction < 3.5 ? 2 : fraction < 7.5 ? 5 : 10;
            return factor * magnitude;
        }

        private static int RowOf(double value, AccelGraphScale scale, int height)
        {
            var row = (int)Math.Round((scale.Max - value) / (scale.Max - scale.Min) * (height - 1));
            return Math.Max(0, Math.Min(height - 1, row));
        }
    }
}
