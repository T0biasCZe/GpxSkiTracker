using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace GpxSkiTracker.Resorts
{
    /// <summary>
    /// Read-only client of the resort data service (docs\slopes\cards\Q9-strediska-data-a-api.md). Three calls are used: the resorts around a point
    /// (with their boundary polygons), the detail of one resort (lifts, boundary) and its mapping (runs and lifts as lines and polygons).
    /// The service is not documented and may change; every failure surfaces as an exception that the callers turn into a message.
    /// </summary>
    public static class SlopesApi
    {
        private const string BaseUrl = "https://my.getslopes.com/api/v2/";
        private const int TimeoutMs = 30000;

        public static Task<string> NearbyAsync(double lat, double lon)
        {
            return GetAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "resorts/bylocation?lat={0:0.#####}&lon={1:0.#####}&radius=16094&allow=osm", lat, lon));
        }

        /// <summary>Search by name anywhere in the world (the answer has the same resort items as the nearby call, under "resorts").</summary>
        public static Task<string> SearchAsync(string query)
        {
            return GetAsync("search?query=" + Uri.EscapeDataString(query) + "&allow=osm");
        }

        public static Task<string> DetailAsync(string id)
        {
            return GetAsync("resorts/" + Uri.EscapeDataString(id) + "?include=maps,siblings&allow=osm");
        }

        public static Task<string> MappingAsync(string id, string generation)
        {
            return GetAsync("resorts/" + Uri.EscapeDataString(id) + "/mapping/" + Uri.EscapeDataString(generation));
        }

        /// <summary>Snow votes, forecast, averages of users and the open / total counts of one resort.</summary>
        public static Task<string> InfoAsync(string id)
        {
            return GetAsync("resorts/" + Uri.EscapeDataString(id) + "?include=conditions,forecast,user_stats&allow=opensnow,osm");
        }

        /// <summary>Live status of lifts and runs; plain text, not JSON. Fails with a WebException (404) for resorts without it.</summary>
        public static Task<string> LiveAsync(string id)
        {
            return GetAsync("resorts/live?resort=" + Uri.EscapeDataString(id), "*/*");
        }

        private static async Task<string> GetAsync(string relative, string accept = "application/json")
        {
            var request = (HttpWebRequest)WebRequest.Create(new Uri(BaseUrl + relative));
            request.Accept = accept;
            var response = Task.Factory.FromAsync<WebResponse>(request.BeginGetResponse, request.EndGetResponse, null);
            var finished = await Task.WhenAny(response, Task.Delay(TimeoutMs));
            if (finished != response)
            {
                request.Abort();
                throw new TimeoutException("Server středisek neodpověděl.");
            }

            using (var r = await response)
            {
                return await Task.Run(() =>
                {
                    using (var reader = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                    {
                        return reader.ReadToEnd();
                    }
                });
            }
        }
    }
}
