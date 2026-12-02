using System;
using System.Collections.Generic;
using System.IO.IsolatedStorage;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GpxSkiTracker.Slopes
{
    /// <summary>Who is signed in (from the sign-in answer or GET account).</summary>
    public sealed class SlopesProfile
    {
        public string Id;
        public string Email;
        public string FirstName;
        public string LastName;
        public string AvatarUrl;

        public string DisplayName
        {
            get
            {
                var name = ((FirstName ?? string.Empty) + " " + (LastName ?? string.Empty)).Trim();
                return name.Length > 0 ? name : (Email ?? string.Empty);
            }
        }

        internal static SlopesProfile From(JObject json)
        {
            return new SlopesProfile
            {
                Id = (string)json["id"],
                Email = (string)json["email"],
                FirstName = (string)json["firstname"],
                LastName = (string)json["lastname"],
                AvatarUrl = (string)json["avatar_url"]
            };
        }

        internal JObject ToJson()
        {
            return new JObject { { "id", Id }, { "email", Email }, { "firstname", FirstName }, { "lastname", LastName }, { "avatar_url", AvatarUrl } };
        }
    }

    /// <summary>A friend from GET account/friends or from a beacon answer.</summary>
    public sealed class SlopesFriend
    {
        public string Id;
        public string Name;
        public string ShortName;
        public string AvatarUrl;

        internal static SlopesFriend From(JToken json)
        {
            return new SlopesFriend
            {
                Id = (string)json["id"],
                Name = (string)json["name"],
                ShortName = (string)json["shortName"],
                AvatarUrl = (string)json["avatar_url"]
            };
        }

        public string Label { get { return !string.IsNullOrWhiteSpace(ShortName) ? ShortName : (Name ?? "?"); } }
    }

    /// <summary>What kind of account an e-mail has (account/emailCheck).</summary>
    public sealed class SlopesEmailCheck
    {
        public bool HasPassword;
        public bool HasGoogle;
        public bool HasApple;

        public bool Exists { get { return HasPassword || HasGoogle || HasApple; } }
    }

    /// <summary>
    /// The Slopes account (docs\ui\ACCOUNT-PLAN.md): e-mail and password only. Only the token and the profile are stored (IsolatedStorage), never the
    /// password. A 401 on any call signs out and leaves <see cref="Expired"/> set, so Nastavení can say so. UI thread for the state and the event.
    /// </summary>
    public static class SlopesAccount
    {
        private const string TokenKey = "slopes.token";
        private const string ProfileKey = "slopes.profile";
        private const string ExpiredKey = "slopes.expired";
        private const string ShareKey = "slopes.share";

        /// <summary>Signed in or out, profile or a setting changed.</summary>
        public static event EventHandler Changed;

        public static string Token { get { return Read<string>(TokenKey, null); } }

        public static bool IsSignedIn { get { return !string.IsNullOrEmpty(Token); } }

        /// <summary>The last sign-in ended with a 401 (the token stopped working); cleared by the next sign-in.</summary>
        public static bool Expired { get { return Read(ExpiredKey, false); } }

        public static SlopesProfile Profile
        {
            get
            {
                var text = Read<string>(ProfileKey, null);
                if (string.IsNullOrEmpty(text)) return null;
                try { return SlopesProfile.From(JObject.Parse(text)); }
                catch { return null; }
            }
        }

        /// <summary>Share my position with friends while recording, and show theirs (account/setLocationShare + beacon).</summary>
        public static bool LocationShare { get { return IsSignedIn && Read(ShareKey, false); } }

        // ---- sign-in ----

        public static async Task<SlopesEmailCheck> EmailCheckAsync(string email)
        {
            var r = await SlopesClient.SendAsync("POST", "account/emailCheck", new JObject { { "email", email.Trim() } }, null);
            if (r.Status == 404) return new SlopesEmailCheck();
            if (!r.Ok) throw new SlopesException(r.Status, SlopesClient.ErrorText(r));
            var json = r.Json;
            return new SlopesEmailCheck
            {
                HasPassword = Bool(json["haspw"]),
                HasGoogle = Bool(json["hassiwg"]),
                HasApple = Bool(json["hassiwa"])
            };
        }

        public static async Task SignInAsync(string email, string password)
        {
            var r = await SlopesClient.SendAsync("POST", "account/signin", new JObject { { "email", email.Trim() }, { "password", password } }, null);
            if (r.Status == 401 || r.Status == 403) throw new SlopesException(r.Status, "Špatný e-mail nebo heslo.");
            if (!r.Ok) throw new SlopesException(r.Status, SlopesClient.ErrorText(r));
            if (string.IsNullOrEmpty(r.AuthorizationHeader)) throw new SlopesException(r.Status, "Slopes nevrátil přihlašovací token.");

            Write(TokenKey, r.AuthorizationHeader);
            Write(ProfileKey, SlopesProfile.From(r.Json).ToJson().ToString(Newtonsoft.Json.Formatting.None));
            Write(ExpiredKey, false);
            RaiseChanged();
        }

        /// <summary>Sends the e-mail with a link to set (or reset) the password. Also the way to a password for an account made with Google or Apple.</summary>
        public static async Task ForgotAsync(string email)
        {
            var r = await SlopesClient.SendAsync("POST", "account/forgot", new JObject { { "email", email.Trim() } }, null);
            if (!r.Ok) throw new SlopesException(r.Status, SlopesClient.ErrorText(r));
        }

        /// <summary>Sets the new password with the token from the e-mailed link (the whole link may be pasted), then signs in.</summary>
        public static async Task ResetPasswordAsync(string email, string linkOrToken, string password)
        {
            var token = TokenFromLink(linkOrToken);
            if (string.IsNullOrEmpty(token)) throw new SlopesException(0, "V odkazu jsem nenašel kód pro změnu hesla.");
            var body = new JObject { { "email", email.Trim() }, { "password", password }, { "password_confirmation", password }, { "token", token } };
            var r = await SlopesClient.SendAsync("POST", "account/resetPassword", body, null);
            if (!r.Ok) throw new SlopesException(r.Status, SlopesClient.ErrorText(r));
            await SignInAsync(email, password);
        }

        /// <summary>The token from a reset link: the "token" query value, otherwise the last path part; a bare token stays as it is.</summary>
        public static string TokenFromLink(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            text = text.Trim();
            var m = Regex.Match(text, @"[?&]token=([^&#\s]+)");
            if (m.Success) return Uri.UnescapeDataString(m.Groups[1].Value);
            if (!text.Contains("/")) return text;
            var path = text.Split('?', '#')[0].TrimEnd('/');
            var last = path.Substring(path.LastIndexOf('/') + 1);
            return last.Length >= 16 ? Uri.UnescapeDataString(last) : null;
        }

        public static void SignOut()
        {
            Remove(TokenKey);
            Remove(ProfileKey);
            Remove(ShareKey);
            RaiseChanged();
        }

        // ---- signed-in calls ----

        /// <summary>A call with the token. 401 signs out (Expired); other errors throw with the server's message.</summary>
        public static async Task<SlopesResponse> CallAsync(string method, string path, JToken body = null, int timeoutMs = 30000)
        {
            var r = await CallRawAsync(method, path, body, timeoutMs);
            if (!r.Ok) throw new SlopesException(r.Status, SlopesClient.ErrorText(r));
            return r;
        }

        /// <summary>Like <see cref="CallAsync"/>, but every answer except 401 is returned as it is (a 303 from POST activities means "duplicate").</summary>
        public static async Task<SlopesResponse> CallRawAsync(string method, string path, JToken body = null, int timeoutMs = 30000)
        {
            var token = Token;
            if (string.IsNullOrEmpty(token)) throw new SlopesException(401, "Nejsi přihlášený ke Slopes.");
            var r = await SlopesClient.SendAsync(method, path, body, token, timeoutMs);
            if (r.Status == 401)
            {
                Write(ExpiredKey, true);
                SignOut();
                throw new SlopesException(401, "Přihlášení ke Slopes vypršelo, přihlas se znovu.");
            }
            return r;
        }

        /// <summary>Re-reads the profile (also checks that the token still works).</summary>
        public static async Task RefreshProfileAsync()
        {
            var r = await CallAsync("GET", "account");
            var json = r.Json;
            if (json["id"] == null && json["data"] is JObject) json = (JObject)json["data"];
            if (json["id"] == null) return;
            Write(ProfileKey, SlopesProfile.From(json).ToJson().ToString(Newtonsoft.Json.Formatting.None));
            RaiseChanged();
        }

        public static async Task SetLocationShareAsync(bool enabled)
        {
            await CallAsync("PATCH", "account/setLocationShare", new JObject { { "enabled", enabled } });
            Write(ShareKey, enabled);
            RaiseChanged();
        }

        public static async Task<List<SlopesFriend>> GetFriendsAsync()
        {
            var r = await CallAsync("GET", "account/friends");
            var list = new List<SlopesFriend>();
            var friends = r.Json["friends"] as JArray;
            if (friends != null) foreach (var f in friends) list.Add(SlopesFriend.From(f));
            list.Sort((a, b) => string.Compare(a.Label, b.Label, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        // ---- storage ----

        private static bool Bool(JToken token)
        {
            if (token == null) return false;
            if (token.Type == JTokenType.Boolean) return (bool)token;
            if (token.Type == JTokenType.Integer) return (long)token != 0;
            return false;
        }

        private static void RaiseChanged()
        {
            var handler = Changed;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        private static T Read<T>(string key, T fallback)
        {
            try
            {
                T value;
                return IsolatedStorageSettings.ApplicationSettings.TryGetValue(key, out value) ? value : fallback;
            }
            catch { return fallback; }
        }

        private static void Write<T>(string key, T value)
        {
            try
            {
                IsolatedStorageSettings.ApplicationSettings[key] = value;
                IsolatedStorageSettings.ApplicationSettings.Save();
            }
            catch { }
        }

        private static void Remove(string key)
        {
            try
            {
                IsolatedStorageSettings.ApplicationSettings.Remove(key);
                IsolatedStorageSettings.ApplicationSettings.Save();
            }
            catch { }
        }
    }
}
