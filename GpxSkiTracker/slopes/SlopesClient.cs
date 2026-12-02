using System;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.Web.Http;
using Windows.Web.Http.Filters;

namespace GpxSkiTracker.Slopes
{
    /// <summary>One answer of the Slopes account API: HTTP status, body text and the token header (only the sign-in answer carries it).</summary>
    public sealed class SlopesResponse
    {
        public int Status;
        public string Body;
        public string AuthorizationHeader;

        public bool Ok { get { return Status >= 200 && Status < 300; } }

        public JObject Json
        {
            get
            {
                try { return string.IsNullOrWhiteSpace(Body) ? new JObject() : JObject.Parse(Body); }
                catch { return new JObject(); }
            }
        }
    }

    /// <summary>Times in the Slopes API are seconds since 1970 as a number (an ISO string is accepted too); the offset of a time zone is hours.</summary>
    public static class SlopesTime
    {
        private static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public static DateTime? FromJson(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return null;
            if (token.Type == JTokenType.Float || token.Type == JTokenType.Integer) return Epoch.AddSeconds((double)token);
            if (token.Type == JTokenType.Date) return ((DateTime)token).ToUniversalTime();
            DateTime parsed;
            if (System.DateTime.TryParse((string)token, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out parsed)) return parsed;
            double seconds;
            return double.TryParse((string)token, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out seconds)
                ? (DateTime?)Epoch.AddSeconds(seconds) : null;
        }

        public static DateTime FromEpochSeconds(double seconds) { return Epoch.AddSeconds(seconds); }

        public static double ToEpochSeconds(DateTime utc) { return Math.Round((utc.ToUniversalTime() - Epoch).TotalSeconds, 3); }
    }

    /// <summary>A call that the server refused, with a message for the user.</summary>
    public sealed class SlopesException : Exception
    {
        public int Status { get; private set; }

        public SlopesException(int status, string message) : base(message) { Status = status; }
    }

    /// <summary>
    /// Plain HTTP to the account part of the Slopes API (docs\slopes\cards\Q11-ucet-synchronizace-sdileni.md): JSON in and out, the account token
    /// in the Authorization header as it is (no "Bearer"). Windows.Web.Http, because the account calls need PATCH and DELETE and the answer's
    /// headers; the cache is off for reading so a poll never returns an old answer.
    /// </summary>
    public static class SlopesClient
    {
        private const string BaseUrl = "https://my.getslopes.com/api/v2/";
        private const int DefaultTimeoutMs = 30000;
        private static HttpClient _client;

        private static HttpClient Client
        {
            get
            {
                if (_client == null)
                {
                    _client = new HttpClient(NewFilter());
                }
                return _client;
            }
        }

        /// <summary>No cache, answers are decompressed, and no automatic redirect: a 303 from POST activities means "duplicate" and has to be seen.</summary>
        private static HttpBaseProtocolFilter NewFilter()
        {
            var filter = new HttpBaseProtocolFilter();
            filter.CacheControl.ReadBehavior = HttpCacheReadBehavior.MostRecent;
            filter.CacheControl.WriteBehavior = HttpCacheWriteBehavior.NoCache;
            filter.AutomaticDecompression = true;
            filter.AllowAutoRedirect = false;
            return filter;
        }

        /// <summary>Files go to and come from the storage addresses the API hands out (signed, so no account token and no cache); own client.</summary>
        private static HttpClient _fileClient;

        private static HttpClient FileClient
        {
            get { return _fileClient ?? (_fileClient = new HttpClient(NewFilter())); }
        }

        /// <summary>GET of a storage address. A gzip file is unpacked (the server may or may not send Content-Encoding).</summary>
        public static async Task<byte[]> GetFileAsync(string url, int timeoutMs = 90000)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https") throw new SlopesException(0, "Neplatná adresa souboru.");
            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                try
                {
                    using (var response = await FileClient.GetAsync(uri).AsTask(cts.Token))
                    {
                        if (!response.IsSuccessStatusCode) throw new SlopesException((int)response.StatusCode, "Soubor se nepodařilo stáhnout (" + (int)response.StatusCode + ").");
                        var buffer = await response.Content.ReadAsBufferAsync().AsTask(cts.Token);
                        var bytes = new byte[buffer.Length];
                        using (var reader = Windows.Storage.Streams.DataReader.FromBuffer(buffer)) reader.ReadBytes(bytes);
                        return GzipCodec.LooksGzipped(bytes) ? GzipCodec.Gunzip(bytes) : bytes;
                    }
                }
                catch (OperationCanceledException) { throw new TimeoutException("Stahování souboru trvalo moc dlouho."); }
                catch (SlopesException) { throw; }
                catch (Exception ex) { throw new SlopesException(0, "Soubor se nepodařilo stáhnout: " + ex.Message.Trim()); }
            }
        }

        /// <summary>PUT of a gzipped text file to a signed storage address, the way the Slopes app does it (Content-Encoding: gzip, text/plain).</summary>
        public static async Task PutGzipFileAsync(string url, byte[] gzipped, int timeoutMs = 120000)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) || uri.Scheme != "https") throw new SlopesException(0, "Neplatná adresa pro nahrání.");
            var request = new HttpRequestMessage(HttpMethod.Put, uri);
            var content = new HttpBufferContent(gzipped.AsBuffer());
            content.Headers.ContentType = new Windows.Web.Http.Headers.HttpMediaTypeHeaderValue("text/plain");
            content.Headers.ContentEncoding.Add(new Windows.Web.Http.Headers.HttpContentCodingHeaderValue("gzip"));
            request.Content = content;
            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                try
                {
                    using (var response = await FileClient.SendRequestAsync(request).AsTask(cts.Token))
                    {
                        if (!response.IsSuccessStatusCode) throw new SlopesException((int)response.StatusCode, "Soubor se nepodařilo nahrát (" + (int)response.StatusCode + ").");
                    }
                }
                catch (OperationCanceledException) { throw new TimeoutException("Nahrávání souboru trvalo moc dlouho."); }
                catch (SlopesException) { throw; }
                catch (Exception ex) { throw new SlopesException(0, "Soubor se nepodařilo nahrát: " + ex.Message.Trim()); }
            }
        }

        public static async Task<SlopesResponse> SendAsync(string method, string path, JToken body, string token, int timeoutMs = DefaultTimeoutMs)
        {
            var request = new HttpRequestMessage(new HttpMethod(method), new Uri(BaseUrl + path));
            request.Headers.TryAppendWithoutValidation("Accept", "application/json");
            if (!string.IsNullOrEmpty(token)) request.Headers.TryAppendWithoutValidation("Authorization", token);
            if (body != null)
            {
                request.Content = new HttpStringContent(body.ToString(Formatting.None), Windows.Storage.Streams.UnicodeEncoding.Utf8, "application/json");
            }

            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                HttpResponseMessage response;
                try
                {
                    response = await Client.SendRequestAsync(request).AsTask(cts.Token);
                }
                catch (OperationCanceledException)
                {
                    throw new TimeoutException("Slopes neodpověděl, zkus to později.");
                }
                catch (Exception ex)
                {
                    throw new SlopesException(0, "Bez připojení k internetu (" + ex.Message.Trim() + ").");
                }

                using (response)
                {
                    string text;
                    try { text = await response.Content.ReadAsStringAsync().AsTask(cts.Token); }
                    catch (OperationCanceledException) { throw new TimeoutException("Slopes neodpověděl, zkus to později."); }

                    string auth;
                    response.Headers.TryGetValue("Authorization", out auth);
                    return new SlopesResponse { Status = (int)response.StatusCode, Body = text, AuthorizationHeader = auth };
                }
            }
        }

        /// <summary>The server's own message from an error answer ("message", "error" or the first of "errors"), or a general text by status.</summary>
        public static string ErrorText(SlopesResponse response)
        {
            try
            {
                var json = response.Json;
                foreach (var key in new[] { "message", "error", "msg" })
                {
                    var value = json[key];
                    if (value != null && value.Type == JTokenType.String && !string.IsNullOrWhiteSpace((string)value)) return (string)value;
                }
                var errors = json["errors"];
                if (errors != null)
                {
                    foreach (var token in errors.Values())
                    {
                        if (token.Type == JTokenType.String) return (string)token;
                        var first = token.First;
                        if (first != null && first.Type == JTokenType.String) return (string)first;
                    }
                }
            }
            catch { }

            switch (response.Status)
            {
                case 401: return "Přihlášení vypršelo nebo je neplatné.";
                case 403: return "Slopes tuto akci nepovolil.";
                case 404: return "Slopes tuto službu nezná (změnilo se API?).";
                case 422: return "Slopes údaje nepřijal.";
                case 429: return "Moc pokusů za sebou, zkus to za 15 minut.";
                default: return "Chyba serveru Slopes (" + response.Status + ").";
            }
        }
    }
}
