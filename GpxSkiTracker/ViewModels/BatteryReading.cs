using System;

namespace GpxSkiTracker.ViewModels
{
    public class BatteryReading
    {
        public DateTime UtcTimestamp { get; set; }

        public int BatteryPercent { get; set; }

        public bool IsCharging { get; set; }

        public bool DisplayAwake { get; set; }
    }
}
