using System;
using System.Collections.Generic;

namespace GpxSkiTracker.ViewModels
{
    public enum TrackingSessionStatus
    {
        Stopped = 0,
        Running = 1,
        Paused = 2
    }

    public class TrackSessionState
    {
        public TrackSessionState()
        {
            Samples = new List<GpsSample>();
            BatteryReadings = new List<BatteryReading>();
            Status = TrackingSessionStatus.Stopped;
        }

        public List<GpsSample> Samples { get; set; }

        public List<BatteryReading> BatteryReadings { get; set; }

        public DateTime SavedUtc { get; set; }

        public DateTime LastFullAnalysisUtc { get; set; }

        public TrackingSessionStatus Status { get; set; }

        public string CurrentTrackColorHex { get; set; }

        public int CurrentSessionStartIndex { get; set; }

        // What the running session is for; old files without it are Ski (enum value 0).
        public RecordingMode Mode { get; set; }

        // The user pressed finish; the recording waits for save / discard on the Dokončení page.
        public bool PendingFinish { get; set; }
    }
}