using System;

namespace GpxSkiTracker.Accel
{
    public enum AccelFilter : byte
    {
        None = 0,
        Box = 1,
        Triangular = 2
    }

    // Options for the high-rate accelerometer log: how fast the sensor is read and how the stream is stored.
    public class AccelSettings
    {
        // Output rates offered in the UI (Hz); 0 means every sensor reading is stored unfiltered.
        public static readonly double[] OutputRateChoices = { 0, 25, 12.5, 6.25 };

        public bool Enabled { get; set; }

        // Sensor rate requested from the phone: 50 or 25 Hz.
        public int InputRateHz { get; set; }

        // Stored rate in Hz; 0 (or anything not below the input rate) means "full quality".
        public double OutputRateHz { get; set; }

        // Downsampling filter, used only when the output rate is below the input rate.
        public AccelFilter Filter { get; set; }

        // Store the per-block standard deviation (vibration level) next to the block mean.
        public bool StoreStdDev { get; set; }

        // Log the gyroscope next to the accelerometer when the phone has one.
        public bool RecordGyro { get; set; }

        public AccelSettings()
        {
            RecordGyro = true;
            InputRateHz = 50;
            OutputRateHz = 0;
            Filter = AccelFilter.Triangular;
            StoreStdDev = true;
        }

        public bool IsRaw
        {
            get { return OutputRateHz <= 0 || OutputRateHz >= InputRateHz; }
        }

        public double EffectiveOutputRateHz
        {
            get { return IsRaw ? InputRateHz : OutputRateHz; }
        }

        public int DecimationFactor
        {
            get { return IsRaw ? 1 : (int)Math.Round(InputRateHz / OutputRateHz); }
        }

        public double InputIntervalMs
        {
            get { return 1000.0 / InputRateHz; }
        }

        public double OutputPeriodMs
        {
            get { return 1000.0 / EffectiveOutputRateHz; }
        }

        public AccelFilter EffectiveFilter
        {
            get { return IsRaw ? AccelFilter.None : Filter; }
        }

        public bool EffectiveStdDev
        {
            get { return !IsRaw && StoreStdDev; }
        }

        public int RecordSizeBytes
        {
            get { return AccelLogFormat.RecordSize(EffectiveStdDev, RecordGyro); }
        }

        public double BytesPerHour
        {
            get { return RecordSizeBytes * EffectiveOutputRateHz * 3600.0; }
        }

        // Snaps every field to a combination the recorder supports.
        public void Normalize()
        {
            if (InputRateHz != 25)
            {
                InputRateHz = 50;
            }

            var matched = 0.0;
            foreach (var choice in OutputRateChoices)
            {
                if (choice > 0 && choice < InputRateHz && Math.Abs(choice - OutputRateHz) < 0.001)
                {
                    matched = choice;
                }
            }

            OutputRateHz = matched;

            if (Filter != AccelFilter.Box)
            {
                Filter = AccelFilter.Triangular;
            }
        }

        public AccelSettings Clone()
        {
            return (AccelSettings)MemberwiseClone();
        }
    }
}
