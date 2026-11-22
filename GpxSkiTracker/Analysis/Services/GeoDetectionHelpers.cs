using System;
using System.Collections.Generic;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.ResortMetadata.Models;

namespace GpxSkiTracker.Analysis.Services
{
    public static class GeoDetectionHelpers
    {
        // Ray-casting algorithm for point-in-polygon
        public static bool IsPointInPolygon(double lat, double lon, IList<GeoPoint> polygon)
        {
            int n = polygon.Count;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double xi = polygon[i].Latitude, yi = polygon[i].Longitude;
                double xj = polygon[j].Latitude, yj = polygon[j].Longitude;
                bool intersect = ((yi > lon) != (yj > lon)) &&
                    (lat < (xj - xi) * (lon - yi) / (yj - yi + 1e-12) + xi);
                if (intersect)
                    inside = !inside;
            }
            return inside;
        }

        // Haversine distance in meters
        public static double DistanceMeters(double lat1, double lon1, double lat2, double lon2)
        {
            const double R = 6371000.0;
            double dLat = DegreesToRadians(lat2 - lat1);
            double dLon = DegreesToRadians(lon2 - lon1);
            double a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                       Math.Cos(DegreesToRadians(lat1)) * Math.Cos(DegreesToRadians(lat2)) *
                       Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            double c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
            return R * c;
        }

        public static double DegreesToRadians(double deg) => deg * Math.PI / 180.0;

        // Returns total distance (meters) covered by points inside polygon
        public static double DistanceInsidePolygon(List<TrackPoint> track, IList<GeoPoint> polygon)
        {
            double total = 0;
            for (int i = 1; i < track.Count; i++)
            {
                var prev = track[i - 1];
                var curr = track[i];
                bool prevIn = IsPointInPolygon(prev.Latitude, prev.Longitude, polygon);
                bool currIn = IsPointInPolygon(curr.Latitude, curr.Longitude, polygon);
                if (prevIn && currIn)
                {
                    total += DistanceMeters(prev.Latitude, prev.Longitude, curr.Latitude, curr.Longitude);
                }
                else if (prevIn || currIn)
                {
                    // Optionally: estimate partial segment inside polygon (not implemented here)
                }
            }
            return total;
        }

        // Returns fraction of lift polyline covered by track (within tolerance)
        public static double FractionOfPolylineCovered(List<TrackPoint> track, List<GeoPoint> polyline, double toleranceMeters)
        {
            if (polyline == null || polyline.Count < 2) return 0;
            double totalLength = 0;
            for (int i = 1; i < polyline.Count; i++)
                totalLength += DistanceMeters(polyline[i - 1].Latitude, polyline[i - 1].Longitude, polyline[i].Latitude, polyline[i].Longitude);
            if (totalLength < 1) return 0;

            // For each segment, check if any track point is within tolerance
            double covered = 0;
            for (int i = 1; i < polyline.Count; i++)
            {
                var a = polyline[i - 1];
                var b = polyline[i];
                double segLen = DistanceMeters(a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                bool segmentCovered = false;
                foreach (var pt in track)
                {
                    double d = DistanceToSegmentMeters(pt.Latitude, pt.Longitude, a.Latitude, a.Longitude, b.Latitude, b.Longitude);
                    if (d <= toleranceMeters)
                    {
                        segmentCovered = true;
                        break;
                    }
                }
                if (segmentCovered)
                    covered += segLen;
            }
            return covered / totalLength;
        }

        // Distance from point to segment (in meters)
        public static double DistanceToSegmentMeters(double px, double py, double x1, double y1, double x2, double y2)
        {
            // Convert to cartesian meters (approx)
            double latAvg = (x1 + x2) / 2.0;
            double mx = (px - x1) * 111320.0;
            double my = (py - y1) * 40075000.0 * Math.Cos(DegreesToRadians(latAvg)) / 360.0;
            double ax = 0;
            double ay = 0;
            double bx = (x2 - x1) * 111320.0;
            double by = (y2 - y1) * 40075000.0 * Math.Cos(DegreesToRadians(latAvg)) / 360.0;
            double t = ((mx - ax) * (bx - ax) + (my - ay) * (by - ay)) / (bx * bx + by * by);
            t = Math.Max(0, Math.Min(1, t));
            double projx = ax + t * (bx - ax);
            double projy = ay + t * (by - ay);
            double dx = mx - projx;
            double dy = my - projy;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}