using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GpxSkiTracker.ViewModels;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Slopes
{
    /// <summary>One day from Slopes, ready to become an archived day.</summary>
    public sealed class SlopesDay
    {
        public string Id;
        public string Version;
        public RecordingMode Mode;
        public string Label;
        public string Equipment;
        public string SnowConditions;
        public string Notes;
        public List<GpsSample> Samples;
    }

    /// <summary>What the synchronization does (docs\ui\ACCOUNT-PLAN.md 3 and 5); all values are kept in IsolatedStorage.</summary>
    public static class SlopesSyncSettings
    {
        private const string DownloadKey = "slopes.sync.download";
        private const string UploadKey = "slopes.sync.upload";
        private const string SkiKey = "slopes.sync.ski";
        private const string TouringKey = "slopes.sync.touring";
        private const string OtherKey = "slopes.sync.other";
        private const string TokenKey = "slopes.sync.token";
        private const string LastKey = "slopes.sync.last";
        private const string DeviceKey = "slopes.device";

        /// <summary>Download days from Slopes (after the app starts, and by hand). Default on.</summary>
        public static bool Download { get { return Read(DownloadKey, true); } set { Write(DownloadKey, value); } }

        /// <summary>Upload a day to Slopes after it is saved. Default off until it has been tried on one day (Deník: hold on a day, "nahrát do Slopes").</summary>
        public static bool Upload { get { return Read(UploadKey, false); } set { Write(UploadKey, value); } }

        /// <summary>Which sports are synchronized: skiing, ski touring, and every other sport that Slopes has (cross-country, snowshoes, bike, ...).</summary>
        public static bool Ski { get { return Read(SkiKey, true); } set { Write(SkiKey, value); ResetToken(); } }
        public static bool Touring { get { return Read(TouringKey, true); } set { Write(TouringKey, value); ResetToken(); } }
        public static bool Other { get { return Read(OtherKey, false); } set { Write(OtherKey, value); ResetToken(); } }

        /// <summary>The answer of the last complete download (account/sync); days from before it are not listed again. Null = everything.</summary>
        public static string SyncToken { get { return Read<string>(TokenKey, null); } set { if (value == null) Remove(TokenKey); else Write(TokenKey, value); } }

        public static DateTime LastSyncUtc
        {
            get { var t = Read(LastKey, 0L); return t > 0 ? new DateTime(t, DateTimeKind.Utc) : DateTime.MinValue; }
            set { Write(LastKey, value.Ticks); }
        }

        /// <summary>A changed sport choice may let in days that an earlier sync skipped, so the next sync starts from the beginning.</summary>
        public static void ResetToken() { Remove(TokenKey); }

        /// <summary>Stable id of this installation for origin_device of the uploaded days (a random GUID, not the phone's identity).</summary>
        public static string DeviceId
        {
            get
            {
                var id = Read<string>(DeviceKey, null);
                if (string.IsNullOrEmpty(id)) { id = Guid.NewGuid().ToString().ToUpperInvariant(); Write(DeviceKey, id); }
                return id;
            }
        }

        public static bool AllowsMode(RecordingMode mode)
        {
            switch (mode)
            {
                case RecordingMode.Ski: return Ski;
                case RecordingMode.SkiTouring: return Touring;
                default: return Other;
            }
        }

        private static bool Read(string key, bool fallback) { return Read<bool>(key, fallback); }

        private static T Read<T>(string key, T fallback)
        {
            try { T v; return IsolatedStorageSettings.ApplicationSettings.TryGetValue(key, out v) ? v : fallback; }
            catch { return fallback; }
        }

        private static void Write<T>(string key, T value)
        {
            try { IsolatedStorageSettings.ApplicationSettings[key] = value; IsolatedStorageSettings.ApplicationSettings.Save(); }
            catch { }
        }

        private static void Remove(string key)
        {
            try { IsolatedStorageSettings.ApplicationSettings.Remove(key); IsolatedStorageSettings.ApplicationSettings.Save(); }
            catch { }
        }
    }

    /// <summary>
    /// Download of the user's days from Slopes into the Deník (docs\ui\ACCOUNT-PLAN.md 3): account/sync lists what changed since the last complete run,
    /// each day is read (GET activities/{id}) and its GPS.csv is turned into an archived day that our analyzer then works on. Days we recorded ourselves
    /// (time overlaps more than half) are linked, not downloaded twice; days deleted in Slopes are only marked. UI thread; state is read by the pages.
    /// </summary>
    public static class SlopesSync
    {
        private const int MaxFilesPerRun = 20;
        private static readonly TimeSpan AutoInterval = TimeSpan.FromHours(1);
        private static bool _autoTried;

        /// <summary>Running, status line or progress changed.</summary>
        public static event EventHandler StateChanged;

        public static bool IsRunning { get; private set; }
        /// <summary>Short Czech status for the pages (what is going on, or how the last run ended).</summary>
        public static string Status { get; private set; }
        /// <summary>0..1 while days are being downloaded, otherwise -1.</summary>
        public static double Progress { get; private set; }

        internal static void Set(bool running, string status, double progress)
        {
            IsRunning = running;
            Status = status;
            Progress = progress;
            var handler = StateChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        private static MainViewModel Vm { get { return App.ViewModel; } }

        /// <summary>Once per run of the app (and not more often than every hour), when signed in, nothing is being recorded and the download is on.</summary>
        public static async void AutoSync()
        {
            if (_autoTried || !SlopesAccount.IsSignedIn || !SlopesSyncSettings.Download) return;
            if (Vm.TrackingStatus != TrackingSessionStatus.Stopped) return;
            if (DateTime.UtcNow - SlopesSyncSettings.LastSyncUtc < AutoInterval) { _autoTried = true; return; }
            _autoTried = true;
            await DownloadAsync();
        }

        /// <summary>The whole download; returns the status line. Never throws.</summary>
        public static async Task<string> DownloadAsync()
        {
            if (IsRunning) return Status;
            if (!SlopesAccount.IsSignedIn) return "Nejsi přihlášený ke Slopes.";
            Set(true, "Zjišťuju, co je ve Slopes nového…", 0);
            string result;
            try
            {
                result = await RunDownloadAsync();
            }
            catch (SlopesException ex) { result = "Synchronizace se nezdařila: " + ex.Message; }
            catch (TimeoutException ex) { result = "Synchronizace se nezdařila: " + ex.Message; }
            catch (Exception ex) { result = "Synchronizace se nezdařila: " + ex.Message; }
            Set(false, result, -1);
            return result;
        }

        private sealed class Change { public string Id; public string Version; }

        private static List<Change> Changes(JToken list)
        {
            var result = new List<Change>();
            var array = list as JArray;
            if (array == null) return result;
            foreach (var item in array)
            {
                var id = (string)item["id"];
                if (!string.IsNullOrEmpty(id)) result.Add(new Change { Id = id, Version = (string)item["version"] ?? string.Empty });
            }
            return result;
        }

        private static async Task<string> RunDownloadAsync()
        {
            var token = SlopesSyncSettings.SyncToken;
            var r = await SlopesAccount.CallAsync("GET", "account/sync" + (string.IsNullOrEmpty(token) ? string.Empty : "?token=" + Uri.EscapeDataString(token)));
            var json = r.Json;
            var activities = json["activities"];
            var newToken = (string)json["token"];

            var created = activities == null ? new List<Change>() : Changes(activities["created"]);
            var updated = activities == null ? new List<Change>() : Changes(activities["updated"]);
            var deleted = activities == null ? new List<Change>() : Changes(activities["deleted"]);

            var marked = 0;
            foreach (var d in deleted)
            {
                var item = Vm.FindBySlopesId(d.Id);
                if (item != null && !item.SlopesDeleted) { item.SlopesDeleted = true; item.RaiseSlopesChanged(); marked++; }
            }
            if (marked > 0) Vm.SaveArchiveIndex();

            var work = new List<Change>();
            foreach (var c in created.Concat(updated))
            {
                if (work.All(w => w.Id != c.Id)) work.Add(c);
            }

            int downloaded = 0, linked = 0, skipped = 0, failed = 0, done = 0, files = 0;
            var firstError = (string)null;
            foreach (var c in work)
            {
                done++;
                Set(true, "Stahuju dny ze Slopes (" + done + " z " + work.Count + ")…", work.Count == 0 ? 0 : (double)(done - 1) / work.Count);
                var existing = Vm.FindBySlopesId(c.Id);
                if (existing != null && existing.SlopesVersion == c.Version && !existing.SlopesDeleted) { skipped++; continue; }
                if (existing != null && !existing.SlopesFromServer)
                {
                    // our own upload coming back (or a day we linked): only remember the version, our copy stays
                    existing.SlopesVersion = c.Version;
                    existing.SlopesDeleted = false;
                    skipped++;
                    continue;
                }
                if (files >= MaxFilesPerRun) break;

                try
                {
                    var outcome = await ImportOneAsync(c, existing);
                    if (outcome == Outcome.Downloaded) { downloaded++; files++; }
                    else if (outcome == Outcome.Linked) linked++;
                    else skipped++;
                }
                catch (SlopesException ex)
                {
                    if (ex.Status == 401) throw;
                    failed++;
                    if (firstError == null) firstError = ex.Message;
                }
                catch (Exception ex)
                {
                    failed++;
                    if (firstError == null) firstError = ex.Message;
                }
            }

            Vm.SaveArchiveIndex();
            var complete = done == work.Count && failed == 0;
            if (complete && !string.IsNullOrEmpty(newToken)) SlopesSyncSettings.SyncToken = newToken;
            SlopesSyncSettings.LastSyncUtc = DateTime.UtcNow;

            var text = new StringBuilder();
            text.Append(downloaded > 0 ? "Staženo dnů: " + downloaded : "Nic nového ke stažení");
            if (linked > 0) text.Append(", spárováno s vlastními: " + linked);
            if (marked > 0) text.Append(", smazáno ve Slopes: " + marked);
            if (done < work.Count) text.Append(". Zbývá dalších " + (work.Count - done) + ", synchronizuj znovu");
            if (failed > 0) text.Append(". Nepovedlo se " + failed + (firstError != null ? " (" + firstError + ")" : string.Empty));
            else text.Append(".");
            return text.ToString();
        }

        private enum Outcome { Downloaded, Linked, Skipped }

        /// <summary>Slopes' sport to our mode: downhill and cat skiing = Ski, backcountry = SkiTouring, everything else = a plain track (Logger).</summary>
        public static RecordingMode ModeFor(string sport)
        {
            switch (sport)
            {
                case "snowdownhill":
                case "snowcat": return RecordingMode.Ski;
                case "snowbackcountry": return RecordingMode.SkiTouring;
                default: return RecordingMode.Logger;
            }
        }

        private static async Task<Outcome> ImportOneAsync(Change c, ArchivedTrackItem existing)
        {
            var r = await SlopesAccount.CallAsync("GET", "activities/" + Uri.EscapeDataString(c.Id));
            var d = r.Json;
            if (d["data"] is JObject && d["id"] == null) d = (JObject)d["data"];

            var mode = ModeFor((string)d["sport_type"]);
            if (!SlopesSyncSettings.AllowsMode(mode)) return Outcome.Skipped;

            var start = SlopesTime.FromJson(d["record_start"]) ?? SlopesTime.FromJson(d["start"]);
            var end = SlopesTime.FromJson(d["record_end"]) ?? SlopesTime.FromJson(d["end"]);
            if (existing == null && start.HasValue && end.HasValue)
            {
                var own = Vm.FindOverlappingOwnDay(start.Value, end.Value);
                if (own != null)
                {
                    Vm.MarkSlopes(own, c.Id, c.Version, false);
                    return Outcome.Linked;
                }
            }

            var url = (string)d["asset_cleanlog_url"];
            if (string.IsNullOrEmpty(url)) url = (string)d["asset_rawlog_url"];
            if (string.IsNullOrEmpty(url)) return Outcome.Skipped;

            var bytes = await SlopesClient.GetFileAsync(url);
            var offsetHours = d["timezone_offset"] != null && d["timezone_offset"].Type != JTokenType.Null ? (double)d["timezone_offset"] : 0.0;
            var samples = await Task.Run(() => ParseGpsCsv(bytes, (int)Math.Round(offsetHours * 60)));
            if (samples.Count < 2) return Outcome.Skipped;

            var names = (d["resort_names"] as JArray) == null ? new string[0] : ((JArray)d["resort_names"]).Select(t => (string)t).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray();
            var conditions = (d["conditions"] as JArray) == null ? null : string.Join(",", ((JArray)d["conditions"]).Select(t => t.Type == JTokenType.String ? (string)t : (string)t["condition"]).Where(t => !string.IsNullOrEmpty(t)));

            var day = new SlopesDay
            {
                Id = c.Id,
                Version = c.Version,
                Mode = mode,
                Label = names.Length > 0 ? string.Join(", ", names) : null,
                Equipment = (string)d["equipment_type"],
                SnowConditions = conditions,
                Notes = (string)d["notes"],
                Samples = samples
            };
            await Vm.ImportSlopesDayAsync(day);
            return Outcome.Downloaded;
        }

        /// <summary>GPS.csv: one fix per line, no header: time (epoch s), lat, lon, altitude, course, speed, vertical accuracy, horizontal accuracy; -1 = not known.</summary>
        public static List<GpsSample> ParseGpsCsv(byte[] bytes, int timezoneOffsetMinutes)
        {
            var samples = new List<GpsSample>();
            var text = Encoding.UTF8.GetString(bytes, 0, bytes.Length);
            var inv = CultureInfo.InvariantCulture;
            var pos = 0;
            while (pos < text.Length)
            {
                var eol = text.IndexOf('\n', pos);
                if (eol < 0) eol = text.Length;
                var line = text.Substring(pos, eol - pos).Trim();
                pos = eol + 1;
                if (line.Length == 0) continue;
                var p = line.Split(',');
                if (p.Length < 3) continue;
                double t, lat, lon;
                if (!double.TryParse(p[0], NumberStyles.Float, inv, out t) || !double.TryParse(p[1], NumberStyles.Float, inv, out lat)
                    || !double.TryParse(p[2], NumberStyles.Float, inv, out lon)) continue;
                if (double.IsNaN(t) || Math.Abs(lat) > 90 || Math.Abs(lon) > 180 || t < 1000000000) continue;

                var time = SlopesTime.FromEpochSeconds(t);
                samples.Add(new GpsSample
                {
                    UtcTimestamp = time,
                    FixTimestampUtc = time,
                    Latitude = lat,
                    Longitude = lon,
                    Altitude = Optional(p, 3, inv, false),
                    CourseDegrees = Optional(p, 4, inv, true),
                    SpeedMetersPerSecond = Optional(p, 5, inv, true),
                    AccuracyMeters = Optional(p, 7, inv, true),
                    TimezoneOffsetMinutes = timezoneOffsetMinutes
                });
            }

            samples.Sort((a, b) => a.UtcTimestamp.CompareTo(b.UtcTimestamp));
            return samples;
        }

        private static double? Optional(string[] p, int i, CultureInfo inv, bool negativeIsMissing)
        {
            double v;
            if (i >= p.Length || !double.TryParse(p[i], NumberStyles.Float, inv, out v) || double.IsNaN(v)) return null;
            if (v == -1.0) return null;
            if (negativeIsMissing && v < 0) return null;
            return v;
        }
    }
}
