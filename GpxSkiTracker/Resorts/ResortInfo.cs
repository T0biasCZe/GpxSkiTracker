using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Resorts
{
    public sealed class ForecastDay
    {
        public DateTime Date;                 // local date of the resort
        public double DayDepthCm, NightDepthCm;
        public string DayType, NightType;     // snow, rain, ice, mixed or null
    }

    /// <summary>
    /// Current state of a resort as the service reports it (docs\slopes\cards\Q10-stav-strediska-pocasi-aktivita.md): snow votes of the
    /// community, snow forecast, daily averages of other users, summary of open lifts and runs. Every part can be missing.
    /// All units are metric (cm, m, s, m/s).
    /// </summary>
    public sealed class ResortInfo
    {
        public string StatusPage;
        public bool SupportsStatus, SupportsLiveStatus;
        public double? BaseAltitude, SummitAltitude;

        // snow reported by the community
        public string SnowDescription;
        public DateTime? SnowAsOfUtc;
        /// <summary>Share of reports per category, for "48hrs", "7days", "14days", "30days" (missing when nobody reported).</summary>
        public Dictionary<string, Dictionary<string, double>> SnowVotes = new Dictionary<string, Dictionary<string, double>>();

        // forecast
        public string ForecastSource;
        public DateTime? ForecastAsOfUtc;
        public List<ForecastDay> Forecast = new List<ForecastDay>();

        // average day of the users of the service at this resort
        public double? AvgVerticalM, AvgDistanceM, AvgRunTimeS, AvgLiftTimeS, AvgSpeedMps, AvgRuns;
        public DateTime? AvgAsOfUtc;

        // open lifts / runs (resorts that publish a status)
        public DateTime? StatusAsOfUtc;
        public int? LiftsOpen, LiftsTotal, RunsOpen, RunsTotal;
        public Dictionary<string, double> RunBreakdown = new Dictionary<string, double>();
        public string LastChangeText;

        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        private static double? Num(JToken t)
        {
            if (t == null || t.Type == JTokenType.Null) return null;
            if (t.Type == JTokenType.Integer || t.Type == JTokenType.Float) return (double)t;
            double d;
            return double.TryParse((string)t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) ? d : (double?)null;
        }

        private static DateTime? Time(JToken t)
        {
            var n = Num(t);
            return n.HasValue && n.Value > 0 ? Epoch.AddSeconds(n.Value) : (DateTime?)null;
        }

        public static ResortInfo Parse(string json)
        {
            var root = JObject.Parse(json);
            var d = (root["data"] as JObject) ?? root;
            var info = new ResortInfo
            {
                StatusPage = (string)d["status_page"],
                SupportsStatus = d["supports_status"] != null && d["supports_status"].Type == JTokenType.Boolean && (bool)d["supports_status"],
                SupportsLiveStatus = d["supports_live_status"] != null && d["supports_live_status"].Type == JTokenType.Boolean && (bool)d["supports_live_status"],
                BaseAltitude = Num(d["stats_base_altitude"]),
                SummitAltitude = Num(d["stats_summit_altitude"]),
                SnowDescription = (string)d["snow_conditions_description"],
                SnowAsOfUtc = Time(d["snow_conditions_as_of"]),
                ForecastSource = (string)d["forecast_source"],
                ForecastAsOfUtc = Time(d["forecast_as_of"]),
                AvgVerticalM = Num(d["user_averages_vertical"]),
                AvgDistanceM = Num(d["user_averages_distance"]),
                AvgRunTimeS = Num(d["user_averages_run_time"]),
                AvgLiftTimeS = Num(d["user_averages_lift_time"]),
                AvgSpeedMps = Num(d["user_averages_avg_speed"]),
                AvgRuns = Num(d["user_averages_runs"]),
                AvgAsOfUtc = Time(d["user_averages_as_of"]),
                StatusAsOfUtc = Time(d["feature_status_as_of"])
            };

            foreach (var key in new[] { "48hrs", "7days", "14days", "30days" })
            {
                var votes = d["snow_conditions_" + key] as JObject;
                if (votes == null) continue;
                var map = new Dictionary<string, double>();
                foreach (var p in votes.Properties())
                {
                    var v = Num(p.Value);
                    if (v.HasValue) map[p.Name] = v.Value;
                }
                if (map.Count > 0) info.SnowVotes[key] = map;
            }

            foreach (var item in (d["forecast_dailies"] as JArray) ?? new JArray())
            {
                var dateText = (string)item["date"];
                DateTimeOffset date;
                if (!DateTimeOffset.TryParse(dateText, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date)) continue;
                info.Forecast.Add(new ForecastDay
                {
                    Date = date.DateTime,
                    DayDepthCm = Num(item["day_depth"]) ?? 0,
                    NightDepthCm = Num(item["night_depth"]) ?? 0,
                    DayType = (string)item["day_precipitation_type"],
                    NightType = (string)item["night_precipitation_type"]
                });
            }

            var lifts = d["feature_status_lifts"] as JObject;
            var runs = d["feature_status_runs"] as JObject;
            if (lifts != null) { info.LiftsOpen = (int?)Num(lifts["open"]); info.LiftsTotal = (int?)Num(lifts["total"]); }
            if (runs != null)
            {
                info.RunsOpen = (int?)Num(runs["open"]);
                info.RunsTotal = (int?)Num(runs["total"]);
                var breakdown = runs["breakdown"] as JObject;   // an empty array means nothing
                if (breakdown != null)
                {
                    foreach (var p in breakdown.Properties())
                    {
                        var v = Num(p.Value);
                        if (v.HasValue && p.Name != "unknown" && v.Value >= 0 && v.Value <= 1) info.RunBreakdown[p.Name] = v.Value;
                    }
                }
                var change = runs["last_change"] as JObject;
                if (change != null && change["date"] != null)
                {
                    DateTime cd;
                    var count = (int?)Num(change["count"]);
                    if (DateTime.TryParse((string)change["date"], System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out cd)
                        && (DateTime.Today - cd).TotalDays < 7 && count.HasValue)
                    {
                        info.LastChangeText = cd.ToString("d. M.", new System.Globalization.CultureInfo("cs-CZ")) + ": změna " + count.Value + " sjezdovek";
                    }
                }
            }
            return info;
        }
    }

    /// <summary>Live status of every lift and run (the plain-text answer of the live call); one digit per element in the order of the mapping.</summary>
    public sealed class ResortLive
    {
        public string Generation;
        public int[] Lifts = new int[0];
        public int[] Runs = new int[0];
        public DateTime? AsOfUtc;

        public static ResortLive Parse(string text)
        {
            var live = new ResortLive();
            var seenGeneration = false;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0) continue;
                var rest = line.Substring(1);
                switch (line[0])
                {
                    case 'n':
                        if (!seenGeneration) { live.Generation = rest.Split(',')[0]; seenGeneration = true; }
                        break;
                    case 'l': live.Lifts = Digits(rest); break;
                    case 'r': live.Runs = Digits(rest); break;
                    case 't':
                        long epoch;
                        if (long.TryParse(rest, out epoch)) live.AsOfUtc = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(epoch);
                        break;
                }
            }
            return live;
        }

        private static int[] Digits(string s)
        {
            return s.Select(c => c >= '0' && c <= '9' ? c - '0' : 9).ToArray();
        }

        public enum Kind { Open, Hold, Scheduled, Closed, Unknown }

        /// <summary>0 closed, 1 open, 2 on hold, 3 scheduled, 4 closed (corrected), 5 open (corrected), 6 groomed, 7/8 partly open, 9 unknown.</summary>
        public static Kind KindOf(int digit)
        {
            switch (digit)
            {
                case 1: case 5: case 6: case 7: case 8: return Kind.Open;
                case 2: return Kind.Hold;
                case 3: return Kind.Scheduled;
                case 0: case 4: return Kind.Closed;
                default: return Kind.Unknown;
            }
        }

        public static string TextOf(int digit)
        {
            switch (digit)
            {
                case 0: case 4: return "zavřeno";
                case 1: case 5: return "otevřeno";
                case 2: return "pozastaveno";
                case 3: return "plánované otevření";
                case 6: return "upraveno";
                case 7: case 8: return "částečně otevřeno";
                default: return "neznámý stav";
            }
        }

        public static bool IsCorrected(int digit) { return digit == 4 || digit == 5 || digit == 8; }
    }
}
