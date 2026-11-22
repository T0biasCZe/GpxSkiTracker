using System;
using System.Collections.Generic;

namespace GpxSkiTracker.Accel
{
    // One downsampled output block: the filtered value at TimeMs plus the weighted spread of the readings it covers.
    public sealed class AccelBlock
    {
        public double TimeMs { get; set; }

        public double MeanX { get; set; }

        public double MeanY { get; set; }

        public double MeanZ { get; set; }

        public double StdX { get; set; }

        public double StdY { get; set; }

        public double StdZ { get; set; }
    }

    // Time based decimator. Blocks sit on a fixed grid of period T (block j is centred on j * T), so the
    // output stays regular even when the sensor timestamps jitter or readings are dropped.
    //
    //   Box:        mean of the readings in [centre - T/2, centre + T/2).
    //   Triangular: weights fall linearly from 1 at the centre to 0 at +-T, so neighbouring blocks overlap.
    //
    // Both kernels add up to 1 across the grid, so the sum of block means times T equals the integral of the input.
    // Integrating acceleration from the downsampled series therefore gives the same velocity change as the full-rate one.
    public sealed class AccelDownsampler
    {
        // A block built from less than this share of the readings it should contain is dropped (start of the stream, gaps).
        // Half is still enough for 2-reading blocks to survive timestamp jitter.
        private const double MinCoverage = 0.5;

        private readonly double periodMs;
        private readonly bool triangular;
        private readonly double minWeight;
        private readonly double minSideWeight;
        private readonly bool checkSides;
        private Accumulator current = new Accumulator();
        private Accumulator next = new Accumulator();
        private long index;
        private bool started;

        public AccelDownsampler(double periodMs, double inputIntervalMs, AccelFilter filter)
        {
            if (filter != AccelFilter.Box && filter != AccelFilter.Triangular)
            {
                throw new ArgumentException("Filter must be Box or Triangular.", "filter");
            }

            if (inputIntervalMs <= 0 || periodMs < inputIntervalMs * 1.5)
            {
                throw new ArgumentOutOfRangeException("periodMs", "Output period must span at least 1.5 input intervals.");
            }

            this.periodMs = periodMs;
            this.triangular = filter == AccelFilter.Triangular;
            this.minWeight = MinCoverage * periodMs / inputIntervalMs;
            this.minSideWeight = minWeight / 2;

            // Blocks of only 2-3 readings are too coarse to demand readings on each side; timestamp jitter would drop good blocks.
            this.checkSides = periodMs / inputIntervalMs >= 3.5;
        }

        // Feeds one reading (times must increase); completed blocks are appended to output.
        public void Add(double timeMs, double x, double y, double z, IList<AccelBlock> output)
        {
            if (triangular)
            {
                AddTriangular(timeMs, x, y, z, output);
            }
            else
            {
                AddBox(timeMs, x, y, z, output);
            }
        }

        private void AddBox(double timeMs, double x, double y, double z, IList<AccelBlock> output)
        {
            var position = timeMs / periodMs + 0.5;
            var cell = (long)Math.Floor(position);
            if (!started)
            {
                started = true;
                index = cell;
            }
            else if (cell > index)
            {
                Emit(index, current, output);
                current.Clear();
                index = cell;
            }
            else if (cell < index)
            {
                return;
            }

            if (position - cell < 0.5)
            {
                current.AddRising(1.0, x, y, z);
            }
            else
            {
                current.Add(1.0, x, y, z);
            }
        }

        private void AddTriangular(double timeMs, double x, double y, double z, IList<AccelBlock> output)
        {
            // The reading lies between grid points `cell` and `cell + 1` and feeds both blocks.
            var position = timeMs / periodMs;
            var cell = (long)Math.Floor(position);
            var fraction = position - cell;
            if (!started)
            {
                started = true;
                index = cell;
            }
            else if (cell > index)
            {
                Advance(cell, output);
            }
            else if (cell < index)
            {
                return;
            }

            current.Add(1.0 - fraction, x, y, z);
            next.AddRising(fraction, x, y, z);
        }

        // Block `index` is complete once a reading beyond its right edge arrives.
        private void Advance(long cell, IList<AccelBlock> output)
        {
            while (index < cell)
            {
                Emit(index, current, output);
                var finished = current;
                current = next;
                next = finished;
                next.Clear();
                index++;

                if (current.Weight <= 0)
                {
                    // Nothing was collected for the following blocks either: a gap, so jump over it.
                    index = cell;
                }
            }
        }

        private void Emit(long cell, Accumulator accumulator, IList<AccelBlock> output)
        {
            if (accumulator.Weight < minWeight)
            {
                return;
            }

            // A block needs readings on both sides of its centre: with one side missing (stream start, next to a gap)
            // the value would lean towards the readings that exist.
            if (checkSides && (accumulator.RisingWeight < minSideWeight || accumulator.Weight - accumulator.RisingWeight < minSideWeight))
            {
                return;
            }

            var inverse = 1.0 / accumulator.Weight;
            var block = new AccelBlock
            {
                TimeMs = cell * periodMs,
                MeanX = accumulator.Sx * inverse,
                MeanY = accumulator.Sy * inverse,
                MeanZ = accumulator.Sz * inverse
            };

            block.StdX = Math.Sqrt(Math.Max(0, accumulator.Sxx * inverse - block.MeanX * block.MeanX));
            block.StdY = Math.Sqrt(Math.Max(0, accumulator.Syy * inverse - block.MeanY * block.MeanY));
            block.StdZ = Math.Sqrt(Math.Max(0, accumulator.Szz * inverse - block.MeanZ * block.MeanZ));
            output.Add(block);
        }

        private sealed class Accumulator
        {
            public double Weight;
            public double RisingWeight;
            public double Sx;
            public double Sy;
            public double Sz;
            public double Sxx;
            public double Syy;
            public double Szz;

            public void Add(double weight, double x, double y, double z)
            {
                Weight += weight;
                Sx += weight * x;
                Sy += weight * y;
                Sz += weight * z;
                Sxx += weight * x * x;
                Syy += weight * y * y;
                Szz += weight * z * z;
            }

            // Adds a reading on the left of the block centre (the rising slope of a triangular block).
            public void AddRising(double weight, double x, double y, double z)
            {
                Add(weight, x, y, z);
                RisingWeight += weight;
            }

            public void Clear()
            {
                Weight = 0;
                RisingWeight = 0;
                Sx = 0;
                Sy = 0;
                Sz = 0;
                Sxx = 0;
                Syy = 0;
                Szz = 0;
            }
        }
    }
}
