using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using GpxSkiTracker.Analysis.ResortMetadata.Models;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Resorts
{
    /// <summary>
    /// The resorts the app knows: an index (boundary of each resort found so far) and, for downloaded ones, the detail and mapping JSON in
    /// isolated storage. Everything works offline once downloaded. A resort is looked up by position, downloaded once and then kept; a newer map
    /// version on the server is offered as an update (never replaced silently while a recording is analysed).
    /// </summary>
    public static class ResortService
    {
        private const string Dir = "resorts";
        private const string IndexFile = "resorts/index.json";

        private static readonly object Gate = new object();
        private static List<ResortEntry> _index;
        private static readonly Dictionary<string, ResortDefinition> Definitions = new Dictionary<string, ResortDefinition>();
        private static DateTime _lastNearbyUtc = DateTime.MinValue;
        private static double _lastNearbyLat, _lastNearbyLon;

        /// <summary>Raised on the calling thread after the index or a download changed.</summary>
        public static event EventHandler Changed;

        public static IList<ResortEntry> Index
        {
            get { lock (Gate) { Load(); return _index.ToList(); } }
        }

        public static ResortEntry Find(string id)
        {
            lock (Gate) { Load(); return _index.FirstOrDefault(e => e.Id == id); }
        }

        /// <summary>The resort whose boundary contains the point; a downloaded one wins over one that is only known.</summary>
        public static ResortEntry FindContaining(double lat, double lon)
        {
            lock (Gate)
            {
                Load();
                var hits = _index.Where(e => e.Contains(lat, lon)).ToList();
                return hits.FirstOrDefault(e => e.Downloaded) ?? hits.FirstOrDefault();
            }
        }

        // ---- storage ----

        private static void Load()
        {
            if (_index != null) return;
            _index = new List<ResortEntry>();
            try
            {
                var json = ReadText(IndexFile);
                if (json != null) _index = JsonConvert.DeserializeObject<List<ResortEntry>>(json) ?? new List<ResortEntry>();
            }
            catch { _index = new List<ResortEntry>(); }
        }

        private static void Save()
        {
            WriteText(IndexFile, JsonConvert.SerializeObject(_index));
        }

        private static string ReadText(string path)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                if (!store.FileExists(path)) return null;
                using (var s = store.OpenFile(path, FileMode.Open, FileAccess.Read))
                using (var r = new StreamReader(s, Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        private static void WriteText(string path, string text)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                if (!store.DirectoryExists(Dir)) store.CreateDirectory(Dir);
                var tmp = path + ".tmp";
                using (var s = store.OpenFile(tmp, FileMode.Create, FileAccess.Write))
                {
                    var bytes = new UTF8Encoding(false).GetBytes(text);
                    s.Write(bytes, 0, bytes.Length);
                }
                if (store.FileExists(path)) store.DeleteFile(path);
                store.MoveFile(tmp, path);
            }
        }

        private static string DetailPath(string id) { return Dir + "/" + id + ".detail.json"; }
        private static string MappingPath(string id) { return Dir + "/" + id + ".mapping.json"; }

        private static void RaiseChanged()
        {
            var h = Changed;
            if (h != null) h(null, EventArgs.Empty);
        }

        // ---- network ----

        /// <summary>Asks the service for the resorts around a point and merges them into the index. Returns how many resorts the index has now.</summary>
        public static async Task<int> RefreshNearbyAsync(double lat, double lon)
        {
            var json = await SlopesApi.NearbyAsync(lat, lon);
            var found = await Task.Run(() => ResortEntry.ParseNearby(json));
            Merge(found);
            lock (Gate)
            {
                _lastNearbyUtc = DateTime.UtcNow;
                _lastNearbyLat = lat;
                _lastNearbyLon = lon;
            }
            RaiseChanged();
            return Index.Count;
        }

        /// <summary>Searches the service by name (also resorts far away) and adds what it finds to the index. Returns the found resorts.</summary>
        public static async Task<List<ResortEntry>> SearchAsync(string query)
        {
            var json = await SlopesApi.SearchAsync(query);
            var found = await Task.Run(() => ResortEntry.ParseNearby(json));
            Merge(found);
            RaiseChanged();
            return found.Select(f => Find(f.Id)).Where(e => e != null).ToList();
        }

        private static void Merge(IEnumerable<ResortEntry> found)
        {
            lock (Gate)
            {
                Load();
                foreach (var f in found)
                {
                    var existing = _index.FirstOrDefault(e => e.Id == f.Id);
                    if (existing == null) { _index.Add(f); continue; }
                    existing.Name = f.Name;
                    existing.Country = f.Country;
                    existing.Latitude = f.Latitude;
                    existing.Longitude = f.Longitude;
                    if (f.Bounds.Count > 0) existing.Bounds = f.Bounds;
                    existing.Generation = f.Generation;
                    existing.HasTrails = f.HasTrails;
                }
                Save();
            }
        }

        /// <summary>Downloads (or updates) one resort: its detail and, when the service has one, the mapping of runs and lifts.</summary>
        public static async Task DownloadAsync(ResortEntry entry)
        {
            var detail = await SlopesApi.DetailAsync(entry.Id);
            string generation = null;
            try
            {
                var d = JObject.Parse(detail);
                var data = (d["data"] as JObject) ?? d;
                generation = (string)data["mapdata_generation"];
            }
            catch { }

            string mapping = null;
            if (!string.IsNullOrEmpty(generation))
            {
                mapping = await SlopesApi.MappingAsync(entry.Id, generation);
            }

            var geometry = await Task.Run(() => ResortGeometry.Parse(detail, mapping));
            lock (Gate)
            {
                Load();
                WriteText(DetailPath(entry.Id), detail);
                if (mapping != null) WriteText(MappingPath(entry.Id), mapping);
                else DeleteFile(MappingPath(entry.Id));
                entry.Downloaded = true;
                entry.DownloadedTrails = mapping != null;
                entry.DownloadedGeneration = generation;
                entry.Generation = generation ?? entry.Generation;
                entry.LiftCount = geometry.Lifts.Count;
                entry.RunCount = geometry.Runs.Count;
                entry.DownloadedUtc = DateTime.UtcNow;
                Definitions.Remove(entry.Id);
                Save();
            }
            RaiseChanged();
        }

        public static void Delete(ResortEntry entry)
        {
            lock (Gate)
            {
                Load();
                DeleteFile(DetailPath(entry.Id));
                DeleteFile(MappingPath(entry.Id));
                entry.Downloaded = false;
                entry.DownloadedTrails = false;
                entry.DownloadedGeneration = null;
                entry.LiftCount = entry.RunCount = 0;
                Definitions.Remove(entry.Id);
                Save();
            }
            RaiseChanged();
        }

        private static void DeleteFile(string path)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                if (store.FileExists(path)) store.DeleteFile(path);
            }
        }

        /// <summary>
        /// For the Záznam page: finds the resort at the position and downloads it when the service knows it and it is not stored yet.
        /// Quietly returns what is available offline when the network fails. Asks the service for the area at most every ten minutes.
        /// </summary>
        public static async Task<ResortEntry> EnsureForPositionAsync(double lat, double lon)
        {
            try
            {
                var entry = FindContaining(lat, lon);
                if (entry == null)
                {
                    var moved = GpxSkiTracker.ViewModels.LiveSessionStats.HaversineMeters(lat, lon, _lastNearbyLat, _lastNearbyLon) > 10000;
                    if (moved || (DateTime.UtcNow - _lastNearbyUtc) > TimeSpan.FromMinutes(10))
                    {
                        await RefreshNearbyAsync(lat, lon);
                        entry = FindContaining(lat, lon);
                    }
                }
                if (entry != null && !entry.Downloaded) await DownloadAsync(entry);
                return entry != null && entry.Downloaded ? entry : null;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine("ResortService.EnsureForPositionAsync: " + ex.Message);
                var known = FindContaining(lat, lon);
                return known != null && known.Downloaded ? known : null;
            }
        }

        // ---- state of a resort: snow, forecast, averages, open lifts ----

        private static string InfoPath(string id) { return Dir + "/" + id + ".info.json"; }

        /// <summary>The last stored state and when it was fetched; null when none.</summary>
        public static ResortInfo CachedInfo(ResortEntry entry, out DateTime fetchedUtc)
        {
            fetchedUtc = DateTime.MinValue;
            try
            {
                var json = ReadText(InfoPath(entry.Id));
                if (json == null) return null;
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    fetchedUtc = store.GetLastWriteTime(InfoPath(entry.Id)).UtcDateTime;
                }
                return ResortInfo.Parse(json);
            }
            catch { return null; }
        }

        /// <summary>Fetches the state of a resort and stores it (the call is meant for every two hours at most).</summary>
        public static async Task<ResortInfo> RefreshInfoAsync(ResortEntry entry)
        {
            var json = await SlopesApi.InfoAsync(entry.Id);
            var info = await Task.Run(() => ResortInfo.Parse(json));
            lock (Gate) { WriteText(InfoPath(entry.Id), json); }
            return info;
        }

        /// <summary>Live lift and run status; null when the service has none for this resort.</summary>
        public static async Task<ResortLive> FetchLiveAsync(ResortEntry entry)
        {
            try
            {
                var text = await SlopesApi.LiveAsync(entry.Id);
                return ResortLive.Parse(text);
            }
            catch (System.Net.WebException) { return null; }
        }

        // ---- data of a downloaded resort ----

        public static ResortGeometry LoadGeometry(ResortEntry entry)
        {
            var detail = ReadText(DetailPath(entry.Id));
            if (detail == null) return null;
            return ResortGeometry.Parse(detail, ReadText(MappingPath(entry.Id)));
        }

        /// <summary>The resort for the run analysis (cached after the first load); null when it is not downloaded.</summary>
        public static ResortDefinition LoadDefinition(ResortEntry entry)
        {
            lock (Gate)
            {
                ResortDefinition def;
                if (Definitions.TryGetValue(entry.Id, out def)) return def;
            }
            var geometry = LoadGeometry(entry);
            if (geometry == null) return null;
            var built = geometry.ToDefinition(entry);
            lock (Gate) { Definitions[entry.Id] = built; }
            return built;
        }

        /// <summary>Resort definition for a track, from the downloaded resorts only; null when the track is in none of them.</summary>
        public static ResortDefinition DefinitionFor(double lat, double lon)
        {
            var entry = FindContaining(lat, lon);
            return entry != null && entry.Downloaded ? LoadDefinition(entry) : null;
        }
    }
}
