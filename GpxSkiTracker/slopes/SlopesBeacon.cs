using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Slopes
{
    /// <summary>Where a friend was last seen (beacon answer "locations" joined with "friends").</summary>
    public sealed class FriendLocation
    {
        public string Id;
        public string Name;
        public string ShortName;
        public string AvatarUrl;
        public double Latitude, Longitude, Elevation;
        public double? Heading;
        public DateTime SeenUtc;
        /// <summary>"recording", "paused" or "ended".</summary>
        public string State;

        public string Label { get { return !string.IsNullOrWhiteSpace(ShortName) ? ShortName : (!string.IsNullOrWhiteSpace(Name) ? Name : "přítel"); } }

        public bool IsStale(DateTime nowUtc) { return nowUtc - SeenUtc > TimeSpan.FromMinutes(10); }
    }

    /// <summary>The state of my own sharing, for the chip on Záznam.</summary>
    public enum BeaconStatus
    {
        Off,
        /// <summary>Sharing is on, nothing sent yet (no fix, not recording).</summary>
        Waiting,
        Sharing,
        /// <summary>Slopes shares only inside a resort it knows.</summary>
        OutsideResort,
        Error
    }

    /// <summary>
    /// Location sharing with Slopes friends (docs\slopes\cards\Q11-ucet-synchronizace-sdileni.md, chapter 7), both ways:
    /// while recording, POST beacon/track every 3 minutes (my position; the answer has the friends' positions); while Záznam is open
    /// and nothing was sent for a minute, GET beacon/poll (only theirs); at the end of the recording DELETE beacon/clear.
    /// Slopes shares only with friends who record in the same resort today, so the resort id ("at") is required and a position
    /// outside every known resort is not sent. UI thread only.
    /// </summary>
    public static class SlopesBeacon
    {
        private static readonly TimeSpan TrackInterval = TimeSpan.FromMinutes(3);
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(60);

        private static readonly Dictionary<string, FriendLocation> _friends = new Dictionary<string, FriendLocation>();
        private static readonly Dictionary<string, SlopesFriend> _profiles = new Dictionary<string, SlopesFriend>();
        private static string _sessionId;
        private static string _lastState;
        private static DateTime _lastTrackUtc = DateTime.MinValue;
        private static DateTime _lastAnswerUtc = DateTime.MinValue;
        private static DateTime _nextTryUtc = DateTime.MinValue;
        private static bool _busy;
        private static bool _sentSomething;

        /// <summary>The friends' positions changed (new answer).</summary>
        public static event EventHandler FriendsChanged;

        /// <summary>My sharing status changed.</summary>
        public static event EventHandler StatusChanged;

        public static BeaconStatus Status { get; private set; }
        public static string LastError { get; private set; }
        public static DateTime LastSentUtc { get { return _lastTrackUtc; } }

        public static IList<FriendLocation> Friends
        {
            get
            {
                var list = new List<FriendLocation>(_friends.Values);
                list.Sort((a, b) => b.SeenUtc.CompareTo(a.SeenUtc));
                return list;
            }
        }

        /// <summary>A new recording starts: a new session id, and the first position goes out at once.</summary>
        public static void OnRecordingStarted()
        {
            _sessionId = Guid.NewGuid().ToString().ToUpperInvariant();
            _lastTrackUtc = DateTime.MinValue;
            _nextTryUtc = DateTime.MinValue;
            _lastState = null;
            SetStatus(SlopesAccount.LocationShare ? BeaconStatus.Waiting : BeaconStatus.Off, null);
        }

        /// <summary>
        /// Called every few seconds while a recording runs or is paused (the power monitor tick). Sends my position when 3 minutes passed,
        /// the state changed (recording / paused) or the first fix of the session arrived.
        /// </summary>
        public static async void Tick(double lat, double lon, double? altitude, double? course, DateTime fixUtc, bool paused)
        {
            if (!SlopesAccount.LocationShare)
            {
                if (Status != BeaconStatus.Off) SetStatus(BeaconStatus.Off, null);
                return;
            }
            if (_busy) return;
            var now = DateTime.UtcNow;
            var state = paused ? "paused" : "recording";
            var due = now - _lastTrackUtc >= TrackInterval || state != _lastState;
            if (!due || now < _nextTryUtc) return;

            var resort = GpxSkiTracker.Resorts.ResortService.FindContaining(lat, lon);
            if (resort == null)
            {
                SetStatus(BeaconStatus.OutsideResort, null);
                _nextTryUtc = now + RetryInterval;
                return;
            }

            if (_sessionId == null) _sessionId = Guid.NewGuid().ToString().ToUpperInvariant();
            var body = new JObject
            {
                { "lat", Math.Round(lat, 6) },
                { "lon", Math.Round(lon, 6) },
                { "ele", Math.Round(altitude ?? 0, 1) },
                { "heading", Math.Round(course ?? 0, 1) },
                { "time", EpochSeconds(fixUtc) },
                { "allow_friends", true },
                { "at", resort.Id },
                { "track_id", null },
                { "state", state },
                { "session_id", _sessionId }
            };

            _busy = true;
            try
            {
                var r = await SlopesAccount.CallAsync("POST", "beacon/track", body, 20000);
                _lastTrackUtc = DateTime.UtcNow;
                _lastState = state;
                _sentSomething = true;
                SetStatus(BeaconStatus.Sharing, null);
                ReadAnswer(r.Json);
            }
            catch (Exception ex)
            {
                _nextTryUtc = DateTime.UtcNow + RetryInterval;
                SetStatus(BeaconStatus.Error, ex.Message);
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>Reads the friends' positions without sending mine (Záznam is open). At most once a minute, and not right after a track answer.</summary>
        public static async Task PollAsync()
        {
            if (!SlopesAccount.LocationShare || _busy) return;
            var now = DateTime.UtcNow;
            if (now - _lastAnswerUtc < PollInterval || now < _nextTryUtc) return;
            _busy = true;
            try
            {
                var r = await SlopesAccount.CallAsync("GET", "beacon/poll", null, 20000);
                ReadAnswer(r.Json);
            }
            catch (Exception ex)
            {
                _nextTryUtc = DateTime.UtcNow + RetryInterval;
                LastError = ex.Message;
            }
            finally
            {
                _busy = false;
            }
        }

        /// <summary>The recording ended (or sharing was turned off, or sign-out): removes my position from Slopes. Best effort.</summary>
        public static async Task ClearAsync()
        {
            var had = _sentSomething;
            _sentSomething = false;
            _sessionId = null;
            _lastState = null;
            _lastTrackUtc = DateTime.MinValue;
            SetStatus(SlopesAccount.LocationShare ? BeaconStatus.Waiting : BeaconStatus.Off, null);
            if (!had || !SlopesAccount.IsSignedIn) return;
            try { await SlopesAccount.CallAsync("DELETE", "beacon/clear", null, 15000); }
            catch (Exception ex) { LastError = ex.Message; }
        }

        /// <summary>Forgets the friends' positions (sharing turned off, signed out).</summary>
        public static void Forget()
        {
            _friends.Clear();
            _lastAnswerUtc = DateTime.MinValue;
            RaiseFriends();
        }

        private static void ReadAnswer(JObject json)
        {
            _lastAnswerUtc = DateTime.UtcNow;
            var friends = json["friends"] as JArray;
            if (friends != null)
            {
                foreach (var f in friends)
                {
                    var p = SlopesFriend.From(f);
                    if (!string.IsNullOrEmpty(p.Id)) _profiles[p.Id] = p;
                }
            }

            var locations = json["locations"] as JArray;
            if (locations == null) { RaiseFriends(); return; }

            var me = SlopesAccount.Profile;
            var seen = new HashSet<string>();
            foreach (var l in locations)
            {
                var id = (string)l["id"];
                var coordinate = l["coordinate"];
                if (string.IsNullOrEmpty(id) || coordinate == null) continue;
                if (me != null && id == me.Id) continue;
                seen.Add(id);

                FriendLocation f;
                if (!_friends.TryGetValue(id, out f)) { f = new FriendLocation { Id = id }; _friends[id] = f; }
                f.Latitude = Number(coordinate["lat"]);
                f.Longitude = Number(coordinate["lon"]);
                f.Elevation = Number(l["ele"]);
                var heading = l["heading"];
                f.Heading = heading != null && heading.Type != JTokenType.Null ? (double?)Number(heading) : null;
                f.SeenUtc = FromEpoch(l["seenAt"]);
                f.State = (string)l["state"] ?? "recording";

                SlopesFriend profile;
                if (_profiles.TryGetValue(id, out profile))
                {
                    f.Name = profile.Name;
                    f.ShortName = profile.ShortName;
                    f.AvatarUrl = profile.AvatarUrl;
                }
            }

            foreach (var id in new List<string>(_friends.Keys)) if (!seen.Contains(id)) _friends.Remove(id);
            RaiseFriends();

            foreach (var f in _friends.Values)
            {
                if (string.IsNullOrEmpty(f.Name) && string.IsNullOrEmpty(f.ShortName)) { var ignored = FillNamesAsync(); break; }
            }
        }

        private static DateTime _lastFriendListUtc = DateTime.MinValue;

        /// <summary>A position came without the friend's name: reads the friend list (at most every 10 minutes).</summary>
        private static async Task FillNamesAsync()
        {
            if (DateTime.UtcNow - _lastFriendListUtc < TimeSpan.FromMinutes(10)) return;
            _lastFriendListUtc = DateTime.UtcNow;
            try
            {
                foreach (var p in await SlopesAccount.GetFriendsAsync())
                {
                    if (!string.IsNullOrEmpty(p.Id)) _profiles[p.Id] = p;
                }
            }
            catch { return; }

            foreach (var f in _friends.Values)
            {
                SlopesFriend profile;
                if (!_profiles.TryGetValue(f.Id, out profile)) continue;
                f.Name = profile.Name;
                f.ShortName = profile.ShortName;
                f.AvatarUrl = profile.AvatarUrl;
            }
            RaiseFriends();
        }

        private static double Number(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return 0;
            try { return (double)token; }
            catch
            {
                double d;
                return double.TryParse((string)token, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0;
            }
        }

        /// <summary>Times are seconds since 1970 as a number; an ISO string is accepted too.</summary>
        private static DateTime FromEpoch(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return DateTime.UtcNow;
            if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer)
            {
                return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds((double)token);
            }
            if (token.Type == JTokenType.Date) return ((DateTime)token).ToUniversalTime();
            DateTime parsed;
            return DateTime.TryParse((string)token, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out parsed)
                ? parsed : DateTime.UtcNow;
        }

        private static double EpochSeconds(DateTime utc)
        {
            return Math.Round((utc.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds, 3);
        }

        private static void SetStatus(BeaconStatus status, string error)
        {
            var changed = status != Status || error != LastError;
            Status = status;
            if (error != null || status != BeaconStatus.Error) LastError = error;
            if (!changed) return;
            var handler = StatusChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        private static void RaiseFriends()
        {
            var handler = FriendsChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }
    }
}
