using System.Collections.Generic;
using System.Linq;
using MapyCzWpClientRT.Terrain3D;
using MapyCzWpSilverlight;

namespace GpxSkiTracker.Resorts
{
    /// <summary>Draws the lifts and runs of a resort on the map: runs coloured by difficulty, lifts as thin light lines.</summary>
    public static class ResortLayer
    {
        private const int MaxPoints = 300;
        private static readonly string[] Keys =
        {
            "resort-lifts", "resort-easy", "resort-mid", "resort-hard", "resort-other",
            "resort-s-open", "resort-s-hold", "resort-s-sched", "resort-s-closed", "resort-s-unknown"
        };

        /// <summary>
        /// Draws the resort. Without <paramref name="live"/> the runs are coloured by difficulty and the lifts are light lines; with it every lift
        /// and run is coloured by its status (open green, on hold orange, scheduled yellow, closed red, unknown grey).
        /// </summary>
        public static void Draw(MapyMapControl map, ResortGeometry g, ResortLive live = null)
        {
            var groups = new Dictionary<string, List<MapLine>>();
            foreach (var k in Keys) groups[k] = new List<MapLine>();

            foreach (var run in g.Runs)
            {
                var pts = run.Axis.Count >= 2 ? run.Axis : Close(run.Area);
                var key = live != null ? StatusKey(live.Runs, run.Index) : Category(run.Difficulty);
                var line = Make(pts, Rgb(key), 4f, false);
                if (line != null) groups[key].Add(line);
            }
            foreach (var lift in g.Lifts)
            {
                var key = live != null ? StatusKey(live.Lifts, lift.Index) : "resort-lifts";
                var line = Make(lift.Points, Rgb(key), live != null ? 3.5f : 2.5f, true);
                if (line != null) groups[key].Add(line);
            }

            map.PostToRenderThread(() =>
            {
                foreach (var kv in groups)
                {
                    if (kv.Value.Count > 0) map.Overlays.SetLines(kv.Key, kv.Value);
                    else map.Overlays.RemoveLines(kv.Key);
                }
            });
        }

        public static void Clear(MapyMapControl map)
        {
            map.PostToRenderThread(() => { foreach (var k in Keys) map.Overlays.RemoveLines(k); });
        }

        private static List<double[]> Close(List<double[]> ring)
        {
            if (ring == null || ring.Count < 3) return new List<double[]>();
            var l = ring.ToList();
            l.Add(ring[0]);
            return l;
        }

        private static string Category(string difficulty)
        {
            switch (difficulty)
            {
                case "very_easy": case "easy": return "resort-easy";
                case "intermediate_easy": case "intermediate": case "intermediate_advanced": return "resort-mid";
                case "advanced_intermediate": case "advanced": case "expert": case "expert_high_exposure": return "resort-hard";
                default: return "resort-other";
            }
        }

        private static string StatusKey(int[] digits, int index)
        {
            var kind = index >= 0 && index < digits.Length ? ResortLive.KindOf(digits[index]) : ResortLive.Kind.Unknown;
            switch (kind)
            {
                case ResortLive.Kind.Open: return "resort-s-open";
                case ResortLive.Kind.Hold: return "resort-s-hold";
                case ResortLive.Kind.Scheduled: return "resort-s-sched";
                case ResortLive.Kind.Closed: return "resort-s-closed";
                default: return "resort-s-unknown";
            }
        }

        private static float[] Rgb(string key)
        {
            switch (key)
            {
                case "resort-lifts": return new[] { 0.95f, 0.95f, 0.95f };
                case "resort-s-open": return new[] { 0.20f, 0.78f, 0.35f };
                case "resort-s-hold": return new[] { 1f, 0.62f, 0.04f };
                case "resort-s-sched": return new[] { 1f, 0.80f, 0f };
                case "resort-s-closed": return new[] { 1f, 0.27f, 0.23f };
                case "resort-s-unknown": return new[] { 0.6f, 0.6f, 0.6f };
                case "resort-easy": return new[] { 0.25f, 0.55f, 0.98f };
                case "resort-mid": return new[] { 0.92f, 0.28f, 0.28f };
                case "resort-hard": return new[] { 0.12f, 0.12f, 0.12f };
                default: return new[] { 0.95f, 0.65f, 0.15f };
            }
        }

        private static MapLine Make(IList<double[]> pts, float[] rgb, float width, bool lift)
        {
            if (pts == null || pts.Count < 2) return null;
            var step = (int)System.Math.Ceiling(pts.Count / (double)MaxPoints);
            var lat = new List<double>();
            var lon = new List<double>();
            for (var i = 0; i < pts.Count; i += step) { lat.Add(pts[i][0]); lon.Add(pts[i][1]); }
            if ((pts.Count - 1) % step != 0) { lat.Add(pts[pts.Count - 1][0]); lon.Add(pts[pts.Count - 1][1]); }
            return new MapLine
            {
                Lat = lat.ToArray(), Lon = lon.ToArray(), Width = width,
                R = rgb[0], G = rgb[1], B = rgb[2], A = 1f,
                CasingWidth = width + 2.5f,
                CasingR = lift ? 0f : 1f, CasingG = lift ? 0f : 1f, CasingB = lift ? 0f : 1f, CasingA = lift ? 0.7f : 0.85f
            };
        }
    }
}
