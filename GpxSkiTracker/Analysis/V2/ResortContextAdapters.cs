using System.Linq;
using GpxSkiTracker.Analysis.ResortMetadata.Models;
using GpxSkiTracker.Resorts;

namespace GpxSkiTracker.Analysis.V2
{
    public static class ResortContextAdapters
    {
        /// <summary>From the downloaded resort (lifts are listed from the bottom to the top station).</summary>
        public static ResortContext FromGeometry(ResortGeometry g, string name)
        {
            var c = new ResortContext { Name = name };
            foreach (var l in g.Lifts)
            {
                if (l.Points.Count < 2) continue;
                c.Lifts.Add(new ResortLiftGeo { Id = l.Id, Name = l.Name, Type = l.Type, Points = l.Points.ToList() });
            }

            foreach (var r in g.Runs)
            {
                if (r.Axis.Count < 2) continue;
                c.Runs.Add(new ResortRunGeo { Id = r.Id, Name = r.Name, Difficulty = r.Difficulty, Axis = r.Axis.ToList() });
            }

            return c;
        }

        /// <summary>From the bundled XML (it has the names of the stations).</summary>
        public static ResortContext FromDefinition(ResortDefinition d)
        {
            var c = new ResortContext { Name = d.Name };
            foreach (var l in d.Lifts)
            {
                var geo = new ResortLiftGeo { Id = l.Id, Name = l.Name, Type = l.LiftType };
                if (l.Polyline != null && l.Polyline.Count >= 2)
                {
                    foreach (var p in l.Polyline) geo.Points.Add(new[] { p.Latitude, p.Longitude });
                }
                else if (l.StartStation != null && l.StartStation.Point != null && l.EndStation != null && l.EndStation.Point != null)
                {
                    geo.Points.Add(new[] { l.StartStation.Point.Latitude, l.StartStation.Point.Longitude });
                    geo.Points.Add(new[] { l.EndStation.Point.Latitude, l.EndStation.Point.Longitude });
                }

                if (geo.Points.Count < 2) continue;
                if (l.StartStation != null) geo.BottomName = l.StartStation.Name;
                if (l.EndStation != null) geo.TopName = l.EndStation.Name;
                c.Lifts.Add(geo);
            }

            return c;
        }
    }
}
