using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.Analysis.V2;
using GpxSkiTracker.Resorts;

/// <summary>Resort files of data\resorts (name.detail.json and name.mapping.json, as the app downloads them): every resort near the track is merged.</summary>
public static class ResortLoader
{
    public static ResortContext For(IList<TrackPoint> track, string dataDir, double radiusMeters, out string names)
    {
        names = "none";
        var dir = Path.Combine(dataDir, "resorts");
        if (!Directory.Exists(dir) || track.Count == 0) return null;
        var mid = track[track.Count / 2];
        var context = new ResortContext { Name = string.Empty };
        var used = new List<string>();
        foreach (var detail in Directory.GetFiles(dir, "*.detail.json"))
        {
            var mapping = detail.Replace(".detail.json", ".mapping.json");
            if (!File.Exists(mapping)) continue;
            var geometry = ResortGeometry.Parse(File.ReadAllText(detail), File.ReadAllText(mapping));
            var near = geometry.Lifts.Any(l => l.Points.Any(p => LiveSessionStatsDistance(p[0], p[1], mid.Latitude, mid.Longitude) < radiusMeters));
            if (!near) continue;
            var part = ResortContextAdapters.FromGeometry(geometry, geometry.Name);
            context.Lifts.AddRange(part.Lifts);
            context.Runs.AddRange(part.Runs);
            used.Add(Path.GetFileName(detail).Replace(".detail.json", "") + " (" + part.Lifts.Count + " lifts)");
        }

        if (context.Lifts.Count == 0) return null;
        names = string.Join(", ", used);
        return context;
    }

    private static double LiveSessionStatsDistance(double lat1, double lon1, double lat2, double lon2)
    {
        return GpxSkiTracker.ViewModels.LiveSessionStats.HaversineMeters(lat1, lon1, lat2, lon2);
    }
}
