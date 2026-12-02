using System.Collections.Generic;

namespace GpxSkiTracker.Analysis.V2
{
    /// <summary>One lift of a resort as the analyzer needs it: a line from the bottom to the top station.</summary>
    public sealed class ResortLiftGeo
    {
        public string Id;
        public string Name;
        public string Type;
        public string BottomName;
        public string TopName;

        /// <summary>Latitude, longitude pairs from the bottom station to the top station.</summary>
        public List<double[]> Points = new List<double[]>();
    }

    /// <summary>One ski run (piste) as an axis line.</summary>
    public sealed class ResortRunGeo
    {
        public string Id;
        public string Name;
        public string Difficulty;

        /// <summary>Latitude, longitude pairs along the run.</summary>
        public List<double[]> Axis = new List<double[]>();
    }

    /// <summary>Resort data for the analysis. Independent of where the data came from.</summary>
    public sealed class ResortContext
    {
        public string Name;
        public List<ResortLiftGeo> Lifts = new List<ResortLiftGeo>();
        public List<ResortRunGeo> Runs = new List<ResortRunGeo>();
    }
}
