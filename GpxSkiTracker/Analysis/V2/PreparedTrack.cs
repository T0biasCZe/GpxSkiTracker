using System;

namespace GpxSkiTracker.Analysis.V2
{
    public enum GapKind
    {
        None = 0,
        Stationary = 1,   // nothing moved during the gap
        Bridged = 2,      // short gap with plausible movement (gondola cabin, forest)
        Hard = 3          // long gap with a displacement: nothing was recorded
    }

    /// <summary>
    /// The usable points of a track (bad fixes and repeats removed) with everything the later steps need as flat arrays.
    /// Index i is the index among the usable points; Orig[i] is the index in the input list.
    /// </summary>
    public sealed class PreparedTrack
    {
        public int Count;
        public int[] Orig;
        public DateTime[] Utc;
        public double[] T;            // seconds since the first usable point
        public double[] X, Y;         // metres in a local plane
        public double[] Alt;          // smoothed altitude, NaN when unknown
        public double[] Speed;        // m/s
        public double[] Course;       // degrees, NaN when unknown or too slow
        public bool[] Good;           // accuracy within the weak limit
        public double[] StepDist;     // metres from the previous usable point
        public GapKind[] GapBefore;
        public bool HasDopplerSpeed;
        public bool[] Doppler;        // Speed[i] is the receiver's (Doppler) speed, not one computed from positions
        public double[] AccelG;       // size of the acceleration at the fix (g), NaN when unknown
        public double[] Vibration;    // spread of the acceleration in the second before the fix (g), NaN when unknown
        public bool HasAccel;

        // origin of the local plane, to place other geometry (lifts) in the same plane
        public double OriginLat, OriginLon, CosLat;

        public void ToPlane(double lat, double lon, out double x, out double y)
        {
            x = (lon - OriginLon) * CosLat * 111320.0;
            y = (lat - OriginLat) * 110574.0;
        }

        public double Dist(int a, int b)
        {
            var dx = X[b] - X[a];
            var dy = Y[b] - Y[a];
            return Math.Sqrt(dx * dx + dy * dy);
        }

        /// <summary>
        /// Distance travelled over a..b. A position counts once it is minStep metres from the last counted one, so the jitter of a standing
        /// receiver adds little while slow walking (under 1 m per second) is not lost. Nothing is counted across a gap longer than maxStepSeconds.
        /// </summary>
        public double PathLength(int a, int b, double minStep, double maxStepSeconds)
        {
            double sum = 0;
            var anchor = a;
            for (var i = a + 1; i <= b; i++)
            {
                if (T[i] - T[i - 1] > maxStepSeconds)
                {
                    anchor = i;
                    continue;
                }

                var d = Dist(anchor, i);
                if (d >= minStep)
                {
                    sum += d;
                    anchor = i;
                }
            }

            return sum;
        }
    }
}
