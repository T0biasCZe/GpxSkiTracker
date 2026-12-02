namespace GpxSkiTracker.Analysis.Models
{
    /// <summary>Finer meaning of a section (SkiSectionType stays for the existing UI). Set by analyzer V2.</summary>
    public enum SkiSectionKind
    {
        None = 0,
        Run = 1,        // Downhill
        Lift = 2,       // Uphill
        Climb = 3,      // Uphill on foot
        LiftQueue = 4,  // Waiting for a lift
        TopStop = 5,    // Waiting at the top station
        Rest = 6,       // Waiting elsewhere
        Glide = 7,      // Transfer, fast
        Walk = 8,       // Transfer, slow
        NoData = 9,     // Unknown: a gap with a displacement, nothing was recorded
        Transition = 10 // Waiting on a ski touring day before or after a climb: skins on or off
    }

    public enum LiftMatchKind
    {
        None = 0,
        Stations = 1,
        Line = 2
    }
}
