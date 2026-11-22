using System;
using System.Collections.Generic;

namespace GpxSkiTracker.ViewModels
{
    public class ArchivedTrackSession
    {
        public ArchivedTrackSession()
        {
            Samples = new List<GpsSample>();
            BatteryReadings = new List<BatteryReading>();
        }

        public DateTime StartUtc { get; set; }

        public DateTime EndUtc { get; set; }

        public List<GpsSample> Samples { get; set; }

        public List<BatteryReading> BatteryReadings { get; set; }
    }
}