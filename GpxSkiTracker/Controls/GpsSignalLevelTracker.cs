namespace GpxSkiTracker.Controls
{
    /// <summary>
    /// Turns GPS accuracy (metres) into 0..4 bars. The level changes only after several consecutive reports agree,
    /// so the indicator does not flicker (W81 guidelines p. 68). Pure logic, no UI.
    /// </summary>
    public sealed class GpsSignalLevelTracker
    {
        private readonly int _confirmations;
        private int _candidate = -1;
        private int _count;

        public GpsSignalLevelTracker(int confirmations = 3)
        {
            _confirmations = confirmations < 1 ? 1 : confirmations;
            Level = 0;
            HasFix = false;
        }

        /// <summary>Confirmed level 0..4.</summary>
        public int Level { get; private set; }

        /// <summary>True once the first valid report arrived.</summary>
        public bool HasFix { get; private set; }

        public static int LevelFor(double accuracyMeters)
        {
            if (double.IsNaN(accuracyMeters) || accuracyMeters <= 0) return 0;
            if (accuracyMeters <= 5) return 4;
            if (accuracyMeters <= 10) return 3;
            if (accuracyMeters <= 20) return 2;
            if (accuracyMeters <= 50) return 1;
            return 0;
        }

        /// <summary>Feeds one report and returns the confirmed level.</summary>
        public int Update(double accuracyMeters)
        {
            var raw = LevelFor(accuracyMeters);
            if (!HasFix)
            {
                HasFix = true;
                Level = raw;          // the first report is taken at once
                _candidate = -1;
                _count = 0;
                return Level;
            }

            if (raw == Level)
            {
                _candidate = -1;
                _count = 0;
            }
            else if (raw == _candidate)
            {
                _count++;
                if (_count >= _confirmations)
                {
                    Level = raw;
                    _candidate = -1;
                    _count = 0;
                }
            }
            else
            {
                _candidate = raw;
                _count = 1;
            }
            return Level;
        }

        /// <summary>No position (location off or lost).</summary>
        public void Reset()
        {
            Level = 0;
            HasFix = false;
            _candidate = -1;
            _count = 0;
        }
    }
}
