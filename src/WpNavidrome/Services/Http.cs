using System;
using System.IO;
using System.Net;
using System.Threading.Tasks;

namespace WpNavidrome
{
    // HttpWebRequest wrapped in Tasks. Windows Phone 8 has no HttpClient
    // without NuGet, and HttpWebRequest has no timeout of its own.
    public static class Http
    {
        // buffer = false streams the body (downloads); true reads it fully
        // before returning (small XML answers).
        public static async Task<HttpWebResponse> GetAsync(string url, bool buffer, int timeoutSeconds)
        {
            var request = (HttpWebRequest)WebRequest.Create(new Uri(url, UriKind.Absolute));
            request.AllowReadStreamBuffering = buffer;
            var response = Task.Factory.FromAsync<WebResponse>(request.BeginGetResponse, request.EndGetResponse, null);
            var first = await Task.WhenAny(response, Task.Delay(TimeSpan.FromSeconds(timeoutSeconds))).ConfigureAwait(false);
            if (first != response)
            {
                request.Abort();
                throw new TimeoutException("the server did not answer within " + timeoutSeconds + " s");
            }
            return (HttpWebResponse)await response.ConfigureAwait(false);
        }

        public static async Task<string> GetStringAsync(string url, int timeoutSeconds)
        {
            var response = await GetAsync(url, true, timeoutSeconds).ConfigureAwait(false);
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                return reader.ReadToEnd();
            }
        }

        public static bool IsXml(HttpWebResponse response)
        {
            var type = response.ContentType ?? "";
            return type.Contains("xml") || type.Contains("json");
        }
    }
}
