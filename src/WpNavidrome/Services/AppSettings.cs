using System;
using System.IO.IsolatedStorage;
using System.Security.Cryptography;
using System.Text;

namespace WpNavidrome
{
    // User settings in isolated storage. The password is encrypted with the
    // phone's data protection API, so it is not stored as plain text.
    public static class AppSettings
    {
        static IsolatedStorageSettings Store
        {
            get { return IsolatedStorageSettings.ApplicationSettings; }
        }

        static T Get<T>(string key, T fallback)
        {
            T value;
            return Store.TryGetValue(key, out value) ? value : fallback;
        }

        static void Set(string key, object value)
        {
            Store[key] = value;
            Store.Save();
        }

        public static string ServerUrl
        {
            get { return Get("server", ""); }
            set { Set("server", (value ?? "").Trim().TrimEnd('/')); }
        }

        public static string User
        {
            get { return Get("user", ""); }
            set { Set("user", (value ?? "").Trim()); }
        }

        public static string Password
        {
            get
            {
                var encrypted = Get<byte[]>("pw", null);
                if (encrypted == null) return "";
                try
                {
                    var plain = ProtectedData.Unprotect(encrypted, null);
                    return Encoding.UTF8.GetString(plain, 0, plain.Length);
                }
                catch (Exception)
                {
                    return "";
                }
            }
            set { Set("pw", ProtectedData.Protect(Encoding.UTF8.GetBytes(value ?? ""), null)); }
        }

        // FLAC, WEBM, WAV and similar do not play on the phone; the server
        // converts them to MP3 for streaming and downloads.
        public static bool ConvertToMp3
        {
            get { return Get("mp3", true); }
            set { Set("mp3", value); }
        }

        public static bool OnlyWifi
        {
            get { return Get("wifi", true); }
            set { Set("wifi", value); }
        }

        public static bool CacheCovers
        {
            get { return Get("covers", true); }
            set { Set("covers", value); }
        }

        // Also copy each download into the phone's music library
        // (Music + Videos). Costs the space twice.
        public static bool SaveToMusicLibrary
        {
            get { return Get("system", true); }
            set { Set("system", value); }
        }

        public static bool OfflineMode
        {
            get { return Get("offline", false); }
            set { Set("offline", value); }
        }

        public static int MaxBitRate
        {
            get { return Get("bitrate", 192); }
            set { Set("bitrate", value); }
        }

        public static bool IsConfigured
        {
            get { return ServerUrl.Length > 0 && User.Length > 0; }
        }
    }
}
