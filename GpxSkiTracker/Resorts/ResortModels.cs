using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GpxSkiTracker.Analysis.ResortMetadata.Models;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Resorts
{
    /// <summary>One resort known to the app (index entry): where it is, its boundary, and what is downloaded.</summary>
    public class ResortEntry
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Country { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        /// <summary>Boundary polygon as {lat, lon} pairs.</summary>
        public List<double[]> Bounds { get; set; }

        /// <summary>Version of the map data on the server (null: the server has no trail details).</summary>
        public string Generation { get; set; }
        public bool HasTrails { get; set; }

        public bool Downloaded { get; set; }
        public string DownloadedGeneration { get; set; }
        public bool DownloadedTrails { get; set; }
        public int LiftCount { get; set; }
        public int RunCount { get; set; }
        public DateTime DownloadedUtc { get; set; }

        public ResortEntry() { Bounds = new List<double[]>(); }

        public bool UpdateAvailable
        {
            get { return Downloaded && HasTrails && Generation != null && Generation != DownloadedGeneration; }
        }

        public bool Contains(double lat, double lon)
        {
            if (Bounds == null || Bounds.Count < 3) return false;
            var inside = false;
            for (int i = 0, j = Bounds.Count - 1; i < Bounds.Count; j = i++)
            {
                double xi = Bounds[i][0], yi = Bounds[i][1], xj = Bounds[j][0], yj = Bounds[j][1];
                if (((yi > lon) != (yj > lon)) && (lat < (xj - xi) * (lon - yi) / (yj - yi + 1e-12) + xi)) inside = !inside;
            }
            return inside;
        }

        public double DistanceMetersTo(double lat, double lon)
        {
            return GpxSkiTracker.ViewModels.LiveSessionStats.HaversineMeters(lat, lon, Latitude, Longitude);
        }

        /// <summary>Reads the list returned by the "resorts around a point" call.</summary>
        public static List<ResortEntry> ParseNearby(string json)
        {
            var result = new List<ResortEntry>();
            var root = JObject.Parse(json);
            var data = (root["data"] ?? root["resorts"]) as JArray;   // "resorts around a point" and "search" differ only in this name
            if (data == null) return result;
            foreach (var item in data)
            {
                var entry = new ResortEntry
                {
                    Id = (string)item["id"],
                    Name = (string)item["name"],
                    Country = (string)item["location_name"],
                    Generation = (string)item["mapdata_generation"],
                    HasTrails = item["has_trail_details"] != null && (bool)item["has_trail_details"]
                };
                if (string.IsNullOrEmpty(entry.Id) || string.IsNullOrEmpty(entry.Name)) continue;
                if (item["closed_on"] != null && item["closed_on"].Type != JTokenType.Null) continue;   // closed resorts are left out
                var c = item["coordinate"];
                if (c != null) { entry.Latitude = (double)c["lat"]; entry.Longitude = (double)c["lon"]; }
                var b = item["bounds"] as JArray;
                if (b != null) foreach (var p in b) entry.Bounds.Add(new[] { (double)p["lat"], (double)p["lon"] });
                result.Add(entry);
            }
            return result;
        }
    }

    public sealed class ResortLine
    {
        public string Id;
        public int Index = -1;            // position in the lifts of the mapping (the live status digits follow it)
        public string Name;
        public string Type;               // gondola, chairlift, draglift, train, other
        public List<double[]> Points = new List<double[]>();   // {lat, lon}
    }

    public sealed class ResortRun
    {
        public string Id;
        public int Index = -1;            // position in the runs of the mapping
        public string Name;
        public string Difficulty;         // very_easy ... expert, off_piste, unknown
        public List<double[]> Axis = new List<double[]>();
        public List<double[]> Area;       // outline of the run, when the data has one
    }

    /// <summary>Lifts and runs of one resort as lines and polygons (parsed from the downloaded JSON).</summary>
    public sealed class ResortGeometry
    {
        public List<ResortLine> Lifts = new List<ResortLine>();
        public List<ResortRun> Runs = new List<ResortRun>();
        public string Name;
        public string Country;
        public double BaseAltitude, SummitAltitude;

        public static ResortGeometry Parse(string detailJson, string mappingJson)
        {
            var g = new ResortGeometry();
            JObject detail = null;
            try { var root = JObject.Parse(detailJson); detail = (root["data"] as JObject) ?? root; } catch { }
            if (detail != null)
            {
                g.Name = (string)detail["name"];
                g.Country = (string)detail["country"] ?? (string)detail["location_name"];
                g.BaseAltitude = detail["stats_base_altitude"] != null && detail["stats_base_altitude"].Type != JTokenType.Null ? (double)detail["stats_base_altitude"] : 0;
                g.SummitAltitude = detail["stats_summit_altitude"] != null && detail["stats_summit_altitude"].Type != JTokenType.Null ? (double)detail["stats_summit_altitude"] : 0;
            }

            if (!string.IsNullOrEmpty(mappingJson))
            {
                var root = JObject.Parse(mappingJson);
                var m = (root["data"] as JObject) ?? root;
                var liftItems = (m["lifts"] as JArray) ?? new JArray();
                for (var li = 0; li < liftItems.Count; li++)
                {
                    var item = liftItems[li];
                    var props = item["properties"];
                    var line = new ResortLine
                    {
                        Index = li,
                        Id = (string)props["slopes_id"],
                        Name = (string)props["name"] ?? (string)props["name_en"] ?? string.Empty,
                        Type = LiftType((string)props["aerialway"])
                    };
                    foreach (var geo in (item["geometries"] as JArray) ?? new JArray())
                    {
                        if ((string)geo["type"] == "LineString") line.Points = Coords(geo["coordinates"]);
                    }
                    if (line.Points.Count >= 2) g.Lifts.Add(line);
                }

                var runItems = (m["runs"] as JArray) ?? new JArray();
                for (var ri = 0; ri < runItems.Count; ri++)
                {
                    var item = runItems[ri];
                    var props = item["properties"];
                    var pisteType = (string)props["piste:type"];
                    if (pisteType == "nordic" || pisteType == "hike" || pisteType == "sled" || pisteType == "skitour" || pisteType == "ski_jump") continue;
                    var run = new ResortRun
                    {
                        Index = ri,
                        Id = (string)props["slopes_id"],
                        Name = (string)props["name"] ?? (string)props["name_en"] ?? string.Empty,
                        Difficulty = (string)props["piste:difficulty"] ?? "unknown"
                    };
                    foreach (var geo in (item["geometries"] as JArray) ?? new JArray())
                    {
                        var type = (string)geo["type"];
                        if (type == "LineString") run.Axis = Coords(geo["coordinates"]);
                        else if (type == "Polygon" && run.Area == null) run.Area = Coords(geo["coordinates"] != null ? geo["coordinates"][0] : null);
                    }
                    if (run.Axis.Count >= 2 || (run.Area != null && run.Area.Count >= 3)) g.Runs.Add(run);
                }
            }

            if (g.Lifts.Count == 0 && detail != null)
            {
                // no mapping: the lifts of the detail are only a start and an end station
                foreach (var l in (detail["lifts"] as JArray) ?? new JArray())
                {
                    var line = new ResortLine { Id = (string)l["id"], Name = (string)l["name"] ?? string.Empty, Type = LiftType((string)l["type"]) };
                    if (l["start"] == null || l["end"] == null) continue;
                    line.Points.Add(new[] { (double)l["start"]["lat"], (double)l["start"]["lon"] });
                    line.Points.Add(new[] { (double)l["end"]["lat"], (double)l["end"]["lon"] });
                    g.Lifts.Add(line);
                }
            }
            return g;
        }

        private static List<double[]> Coords(JToken array)
        {
            var list = new List<double[]>();
            var a = array as JArray;
            if (a == null) return list;
            foreach (var p in a) list.Add(new[] { (double)p[1], (double)p[0] });   // the data is [lon, lat]
            return list;
        }

        /// <summary>Lift kind of the service (mapping: aerialway tag, detail: type) reduced to the names the app knows.</summary>
        public static string LiftType(string t)
        {
            switch ((t ?? string.Empty).ToLowerInvariant())
            {
                case "gondola": case "cable_car": case "funitel": case "cage": case "tram": return "gondola";
                case "chair_lift": case "chair": case "mixed_lift": case "hybrid": return "chairlift";
                case "t-bar": case "j-bar": case "rope_tow": case "platter": case "magic_carpet":
                case "ground_rope_tow": case "ground_tbar": case "ground_jbar": case "ground_platter": case "ground_carpet": return "draglift";
                case "railway": return "train";
                default: return "other";
            }
        }

        // ---- conversion for the run analysis ----

        public ResortDefinition ToDefinition(ResortEntry entry)
        {
            var def = new ResortDefinition { Id = entry.Id, Name = entry.Name, Country = entry.Country };
            if (entry.Bounds.Count > 0)
            {
                def.Bounds = new ResortBounds
                {
                    TopLeft = new GeoPoint { Latitude = entry.Bounds.Max(p => p[0]), Longitude = entry.Bounds.Min(p => p[1]) },
                    BottomRight = new GeoPoint { Latitude = entry.Bounds.Min(p => p[0]), Longitude = entry.Bounds.Max(p => p[1]) }
                };
            }
            def.Center = new GeoPoint { Latitude = entry.Latitude, Longitude = entry.Longitude };

            foreach (var l in Lifts)
            {
                var lift = new LiftDefinition
                {
                    Id = l.Id, Name = l.Name, LiftType = l.Type,
                    StartStation = new StationDefinition { Name = string.Empty, Point = ToGeo(l.Points[0]) },
                    EndStation = new StationDefinition { Name = string.Empty, Point = ToGeo(l.Points[l.Points.Count - 1]) }
                };
                lift.Polyline = l.Points.Select(ToGeo).ToList();
                def.Lifts.Add(lift);
            }

            foreach (var r in Runs)
            {
                var outline = r.Area != null && r.Area.Count >= 3 ? r.Area : Buffer(r.Axis, 25);
                if (outline.Count < 3) continue;
                var length = Length(r.Axis.Count >= 2 ? r.Axis : outline);
                def.Slopes.Add(new SlopeDefinition
                {
                    Id = r.Id, Name = r.Name, Difficulty = r.Difficulty,
                    DetectionMode = SlopeDetectionMode.Polygon,
                    MinDistanceInside = Math.Min(120, Math.Max(40, length * 0.5)),
                    Polygon = outline.Select(ToGeo).ToList()
                });
            }
            return def;
        }

        private static GeoPoint ToGeo(double[] p)
        {
            return new GeoPoint { Latitude = p[0], Longitude = p[1] };
        }

        private static double Length(IList<double[]> pts)
        {
            double sum = 0;
            for (var i = 1; i < pts.Count; i++)
                sum += GpxSkiTracker.ViewModels.LiveSessionStats.HaversineMeters(pts[i - 1][0], pts[i - 1][1], pts[i][0], pts[i][1]);
            return sum;
        }

        /// <summary>Outline of a line widened by <paramref name="halfWidth"/> metres to both sides (the line is simplified first).</summary>
        public static List<double[]> Buffer(IList<double[]> axis, double halfWidth)
        {
            var pts = new List<double[]>();
            var step = (int)Math.Ceiling(axis.Count / 60.0);
            for (var i = 0; i < axis.Count; i += step) pts.Add(axis[i]);
            if (pts.Count == 0 || pts[pts.Count - 1] != axis[axis.Count - 1]) pts.Add(axis[axis.Count - 1]);
            if (pts.Count < 2) return new List<double[]>();

            var left = new List<double[]>();
            var right = new List<double[]>();
            for (var i = 0; i < pts.Count; i++)
            {
                var a = pts[Math.Max(0, i - 1)];
                var b = pts[Math.Min(pts.Count - 1, i + 1)];
                var cos = Math.Cos(pts[i][0] * Math.PI / 180);
                var dx = (b[1] - a[1]) * cos;     // east, in degrees of latitude
                var dy = b[0] - a[0];             // north
                var len = Math.Sqrt(dx * dx + dy * dy);
                if (len < 1e-12) continue;
                var nx = -dy / len; var ny = dx / len;                  // unit normal (east, north)
                var offDeg = halfWidth / 111320.0;
                left.Add(new[] { pts[i][0] + ny * offDeg, pts[i][1] + nx * offDeg / cos });
                right.Add(new[] { pts[i][0] - ny * offDeg, pts[i][1] - nx * offDeg / cos });
            }
            right.Reverse();
            left.AddRange(right);
            return left;
        }
    }
}
