using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GpxSkiTracker.Analysis;
using GpxSkiTracker.Analysis.Models;
using GpxSkiTracker.ViewModels;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Slopes
{
    /// <summary>
    /// Upload of one saved day to the Slopes account, the way the Slopes app does it (found in its code, see docs\slopes\cards\Q11):
    /// 1. PUT activities/requestUploadEndpoints for the new id and the file names, 2. PUT each gzipped CSV to its signed address,
    /// 3. POST activities with the day's data, the sections and the file addresses. A 303 answer means Slopes already has the day
    /// (the body names it): then our day is only linked to it. UI thread.
    /// </summary>
    public static class SlopesUpload
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>Whether a saved day may go to Slopes by itself (signed in, upload on, a sport that is synchronized, not there yet).</summary>
        public static bool ShouldUpload(ArchivedTrackItem item)
        {
            return item != null && !item.IsLive && SlopesAccount.IsSignedIn && SlopesSyncSettings.Upload && CanUpload(item);
        }

        /// <summary>Slopes knows skiing and ski touring of ours; a day that is already linked stays as it is.</summary>
        public static bool CanUpload(ArchivedTrackItem item)
        {
            return item != null && string.IsNullOrEmpty(item.SlopesId)
                && (item.Mode == RecordingMode.Ski || item.Mode == RecordingMode.SkiTouring)
                && SlopesSyncSettings.AllowsMode(item.Mode);
        }

        public static async Task<string> UploadAsync(ArchivedTrackItem item)
        {
            if (SlopesSync.IsRunning) return "Synchronizace už běží.";
            if (!SlopesAccount.IsSignedIn) return "Nejsi přihlášený ke Slopes.";
            if (!CanUpload(item)) return "Tenhle den se nahrát nedá.";
            SlopesSync.Set(true, "Nahrávám den do Slopes…", -1);
            string result;
            try
            {
                result = await RunAsync(item);
            }
            catch (SlopesException ex) { result = "Nahrání se nezdařilo: " + ex.Message; }
            catch (TimeoutException ex) { result = "Nahrání se nezdařilo: " + ex.Message; }
            catch (Exception ex) { result = "Nahrání se nezdařilo: " + ex.Message; }
            SlopesSync.Set(false, result, -1);
            return result;
        }

        private static async Task<string> RunAsync(ArchivedTrackItem item)
        {
            var vm = App.ViewModel;
            var samples = (await Task.Run(() => vm.LoadArchivedSamples(item))).Where(s => !s.IsRepeat).ToList();
            if (samples.Count < 10) return "Záznam má málo bodů, nenahrávám.";

            // the same conversion as everywhere else, so the analysis gives the same sections as the Detail page
            var points = MainViewModel.ToTrackPoints(samples);

            SlopesSync.Set(true, "Analyzuju den před nahráním…", -1);
            var sections = await Task.Run(() => AnalysisService.Analyze(points, item.Mode, item.FileName, p => { }).Sections.ToList());

            SlopesSync.Set(true, "Připravuju soubory…", -1);
            var files = await Task.Run(() =>
            {
                var csv = Encoding.UTF8.GetBytes(BuildCsv(samples));
                var gz = GzipCodec.Gzip(csv);
                return new Dictionary<string, byte[]> { { "GPS.csv", gz }, { "RawGPS.csv", gz } };
            });

            var id = Guid.NewGuid().ToString().ToUpperInvariant();
            SlopesSync.Set(true, "Žádám Slopes o místo pro soubory…", -1);
            var ep = await SlopesAccount.CallAsync("PUT", "activities/requestUploadEndpoints",
                new JObject { { "activityId", id }, { "assets", new JArray(files.Keys) } });
            var endpoints = ep.Json["uploadEndpoints"] as JObject;
            if (endpoints == null) throw new SlopesException(0, "Slopes nevrátil adresy pro soubory.");

            var urls = new Dictionary<string, string>();
            var n = 0;
            foreach (var file in files)
            {
                var url = (string)endpoints[file.Key];
                if (string.IsNullOrEmpty(url)) throw new SlopesException(0, "Slopes nevrátil adresu pro " + file.Key + ".");
                SlopesSync.Set(true, "Nahrávám soubory (" + (++n) + " z " + files.Count + ")…", (double)(n - 1) / files.Count);
                await SlopesClient.PutGzipFileAsync(url, file.Value);
                urls[file.Key] = url;
            }

            SlopesSync.Set(true, "Zakládám den ve Slopes…", -1);
            var body = BuildBody(id, item, samples, points, sections, urls);
            var response = await SlopesAccount.CallRawAsync("POST", "activities", body, 60000);
            if (response.Status == 303)
            {
                var replacement = (string)response.Json["replacement"];
                if (!string.IsNullOrEmpty(replacement) && replacement != id)
                {
                    vm.MarkSlopes(item, replacement, string.Empty, false);
                    return "Slopes už tenhle den má, spárováno s ním.";
                }
                throw new SlopesException(303, "Slopes odpověděl duplicitou sám na sebe.");
            }
            if (!response.Ok) throw new SlopesException(response.Status, SlopesClient.ErrorText(response));

            var data = response.Json["data"];
            var version = data == null ? null : (string)data["version"];
            vm.MarkSlopes(item, id, version ?? string.Empty, false);
            return "Den je nahraný do Slopes.";
        }

        // ---- GPS.csv ----

        private static string BuildCsv(List<GpsSample> samples)
        {
            var sb = new StringBuilder(samples.Count * 90);
            foreach (var s in samples)
            {
                sb.Append(SlopesTime.ToEpochSeconds(s.UtcTimestamp).ToString("0.000000", Inv)).Append(',')
                  .Append(s.Latitude.ToString("0.000000", Inv)).Append(',')
                  .Append(s.Longitude.ToString("0.000000", Inv)).Append(',')
                  .Append((s.Altitude ?? -1.0).ToString("0.000000", Inv)).Append(',')
                  .Append((s.CourseDegrees ?? -1.0).ToString("0.0", Inv)).Append(',')
                  .Append((s.SpeedMetersPerSecond ?? -1.0).ToString("0.000000", Inv)).Append(',')
                  .Append("-1.0,")
                  .Append((s.AccuracyMeters ?? -1.0).ToString("0.0", Inv)).Append('\n');
            }
            return sb.ToString();
        }

        // ---- the activity ----

        private static JObject BuildBody(string id, ArchivedTrackItem item, List<GpsSample> samples, List<TrackPoint> points,
            List<SkiSection> sections, Dictionary<string, string> urls)
        {
            var first = samples[0];
            var last = samples[samples.Count - 1];
            var actions = BuildActions(points, sections);

            double minLat = double.MaxValue, maxLat = double.MinValue, minLon = double.MaxValue, maxLon = double.MinValue;
            double peak = double.MinValue, top = 0;
            foreach (var s in samples)
            {
                minLat = Math.Min(minLat, s.Latitude); maxLat = Math.Max(maxLat, s.Latitude);
                minLon = Math.Min(minLon, s.Longitude); maxLon = Math.Max(maxLon, s.Longitude);
                if (s.Altitude.HasValue) peak = Math.Max(peak, s.Altitude.Value);
                if (s.SpeedMetersPerSecond.HasValue) top = Math.Max(top, s.SpeedMetersPerSecond.Value);
            }
            if (peak == double.MinValue) peak = 0;

            double vertical = 0;
            foreach (var a in actions) if ((string)a["type"] == "Run") vertical += (double)a["vertical"];

            var resort = ResortsFor(first);
            var conditions = string.IsNullOrWhiteSpace(item.SnowConditions)
                ? new JArray()
                : new JArray(item.SnowConditions.Split(',').Select(c => c.Trim()).Where(c => c.Length > 0));

            var body = new JObject
            {
                { "id", id },
                { "origin_device", SlopesSyncSettings.DeviceId },
                { "resort_ids", new JArray(resort) },
                { "timezone_offset", Math.Round(first.TimezoneOffsetMinutes / 60.0, 2) },
                { "equipment_type", string.IsNullOrEmpty(item.Equipment) ? "ski" : item.Equipment },
                { "sport_type", item.Mode == RecordingMode.SkiTouring ? "snowbackcountry" : "snowdownhill" },
                { "source", "gpx" },
                { "start", SlopesTime.ToEpochSeconds(first.UtcTimestamp) },
                { "end", SlopesTime.ToEpochSeconds(last.UtcTimestamp) },
                { "record_start", SlopesTime.ToEpochSeconds(first.UtcTimestamp) },
                { "record_end", SlopesTime.ToEpochSeconds(last.UtcTimestamp) },
                { "favorite", false },
                { "processed_by_build", 0 },
                { "actions", actions },
                { "center_lat", Math.Round((minLat + maxLat) / 2, 6) },
                { "center_long", Math.Round((minLon + maxLon) / 2, 6) },
                { "distance", Math.Round(item.DistanceMeters, 1) },
                { "peak_altitude", Math.Round(peak, 1) },
                { "altitude_offset", 0.0 },
                { "vertical", Math.Round(vertical, 1) },
                { "ascent", Math.Round(item.AscentMeters, 1) },
                { "descent", Math.Round(item.DescentMeters, 1) },
                { "top_speed", Math.Round(top, 2) },
                { "rode_with", new JArray() },
                { "conditions", conditions },
                { "source_device", "GpxSkiTracker (Windows Phone)" }
            };
            if (!string.IsNullOrWhiteSpace(item.Notes)) body["notes"] = item.Notes.Trim();
            string gps, raw;
            if (urls.TryGetValue("GPS.csv", out gps)) body["asset_cleanlog_url"] = gps;
            if (urls.TryGetValue("RawGPS.csv", out raw)) body["asset_rawlog_url"] = raw;
            return body;
        }

        private static IEnumerable<string> ResortsFor(GpsSample first)
        {
            try
            {
                var resort = GpxSkiTracker.Resorts.ResortService.FindContaining(first.Latitude, first.Longitude);
                if (resort != null && !string.IsNullOrEmpty(resort.Id)) return new[] { resort.Id };
            }
            catch { }
            return new string[0];
        }

        /// <summary>Runs, lifts and climbs of our analyzer as Slopes sections; waiting, queues and transfers are not sections in Slopes.</summary>
        private static JArray BuildActions(List<TrackPoint> points, List<SkiSection> sections)
        {
            var result = new JArray();
            int runs = 0, lifts = 0, climbs = 0;
            foreach (var s in sections.OrderBy(x => x.StartUtc))
            {
                string type;
                switch (s.Kind)
                {
                    case SkiSectionKind.Run: type = "Run"; break;
                    case SkiSectionKind.Lift: type = "Lift"; break;
                    case SkiSectionKind.Climb: type = "Climb"; break;
                    case SkiSectionKind.None:
                        type = s.Type == SkiSectionType.Downhill ? "Run" : s.Type == SkiSectionType.Uphill ? "Lift" : null;
                        break;
                    default: type = null; break;
                }
                if (type == null) continue;

                var from = Math.Max(0, s.StartPointIndex);
                var to = Math.Min(points.Count - 1, s.EndPointIndex);
                if (to - from < 1) continue;

                double minLat = double.MaxValue, maxLat = double.MinValue, minLon = double.MaxValue, maxLon = double.MinValue;
                double minAlt = double.MaxValue, maxAlt = double.MinValue, ascent = 0, descent = 0, minSpeed = double.MaxValue, topSpeed = 0;
                TrackPoint topPoint = null;
                double? prevAlt = null;
                for (var i = from; i <= to; i++)
                {
                    var p = points[i];
                    minLat = Math.Min(minLat, p.Latitude); maxLat = Math.Max(maxLat, p.Latitude);
                    minLon = Math.Min(minLon, p.Longitude); maxLon = Math.Max(maxLon, p.Longitude);
                    if (p.Altitude.HasValue)
                    {
                        minAlt = Math.Min(minAlt, p.Altitude.Value); maxAlt = Math.Max(maxAlt, p.Altitude.Value);
                        if (prevAlt.HasValue)
                        {
                            var delta = p.Altitude.Value - prevAlt.Value;
                            if (delta > 0) ascent += delta; else descent -= delta;
                        }
                        prevAlt = p.Altitude;
                    }
                    if (p.SpeedMps.HasValue)
                    {
                        minSpeed = Math.Min(minSpeed, p.SpeedMps.Value);
                        if (p.SpeedMps.Value >= topSpeed) { topSpeed = p.SpeedMps.Value; topPoint = p; }
                    }
                }
                if (minAlt == double.MaxValue) { minAlt = 0; maxAlt = 0; }
                if (minSpeed == double.MaxValue) minSpeed = 0;
                if (topPoint == null) topPoint = points[from];

                var duration = (s.EndUtc - s.StartUtc).TotalSeconds;
                if (duration <= 0) continue;
                var vertical = type == "Run" ? s.EffectiveVerticalMeters : Math.Abs(s.AltitudeChangeMeters);
                var local = s.StartUtc.AddMinutes(points[from].TimezoneOffsetMinutes);
                var number = type == "Run" ? ++runs : type == "Lift" ? ++lifts : ++climbs;

                var action = new JObject
                {
                    { "type", type },
                    { "start", SlopesTime.ToEpochSeconds(s.StartUtc) },
                    { "end", SlopesTime.ToEpochSeconds(s.EndUtc) },
                    { "duration", Math.Round(duration, 1) },
                    { "distance", Math.Round(s.DistanceMeters, 1) },
                    { "vertical", Math.Round(Math.Abs(vertical), 1) },
                    { "ascent", Math.Round(ascent, 1) },
                    { "descent", Math.Round(descent, 1) },
                    { "average_speed", Math.Round(s.AverageSpeedMetersPerSecond, 2) },
                    { "top_speed", Math.Round(topSpeed, 2) },
                    { "min_speed", Math.Round(minSpeed, 2) },
                    { "top_speed_location", new JObject { { "lat", topPoint.Latitude }, { "long", topPoint.Longitude }, { "altitude", topPoint.Altitude ?? 0.0 } } },
                    { "min_lat", minLat }, { "max_lat", maxLat }, { "min_long", minLon }, { "max_long", maxLon },
                    { "min_altitude", Math.Round(minAlt, 1) }, { "max_altitude", Math.Round(maxAlt, 1) },
                    { "number_of_type", number },
                    { "time_of_day", local.Hour >= 5 && local.Hour < 12 ? 0 : local.Hour >= 12 && local.Hour < 17 ? 1 : local.Hour >= 17 && local.Hour < 21 ? 2 : 3 }
                };
                if (type == "Lift" && !string.IsNullOrEmpty(s.LiftId)) action["track_ids"] = s.LiftId;
                result.Add(action);
            }
            return result;
        }
    }
}
