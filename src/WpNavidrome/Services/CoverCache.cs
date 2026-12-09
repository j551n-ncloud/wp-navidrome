using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using AudioPlaybackAgent;

namespace WpNavidrome
{
    // Album covers from the server (getCoverArt), stored as Covers/<id>.jpg
    // so they also show offline and on the lock screen.
    //
    // Each download is a full HTTPS round trip (often through the tunnel), so:
    // - list thumbnails share a few parallel slots instead of one strict queue,
    //   so a long list does not take N round trips back to back;
    // - an "urgent" cover (player, playlist header) skips the slots, so it does
    //   not wait behind every thumbnail of the list underneath it;
    // - two requests for the same cover share one download.
    public static class CoverCache
    {
        const int ParallelDownloads = 3;
        static readonly SemaphoreSlim Slots = new SemaphoreSlim(ParallelDownloads);
        static readonly Dictionary<string, Task<bool>> InFlight = new Dictionary<string, Task<bool>>();

        public static bool IsCached(string coverId)
        {
            var path = PlaylistStore.CoverPath(coverId);
            return path != null && Storage.Exists(path);
        }

        // Downloads the cover into the cache if it is not there yet.
        public static Task<bool> EnsureAsync(string coverId, bool urgent = false)
        {
            if (IsCached(coverId)) return Task.FromResult(true);
            lock (InFlight)
            {
                Task<bool> running;
                if (InFlight.TryGetValue(coverId, out running)) return running;
                var task = Task.Run(() => FetchAsync(coverId, urgent));
                InFlight[coverId] = task;
                task.ContinueWith(_ => { lock (InFlight) InFlight.Remove(coverId); }, TaskScheduler.Default);
                return task;
            }
        }

        static async Task<bool> FetchAsync(string coverId, bool urgent)
        {
            if (!urgent) await Slots.WaitAsync().ConfigureAwait(false);
            try
            {
                return await DownloadAsync(coverId).ConfigureAwait(false);
            }
            finally
            {
                if (!urgent) Slots.Release();
            }
        }

        static async Task<bool> DownloadAsync(string coverId)
        {
            var path = PlaylistStore.CoverPath(coverId);
            if (path == null) return false;
            if (Storage.Exists(path)) return true;
            if (AppSettings.OfflineMode) return false;
            try
            {
                var response = await Http.GetAsync(Subsonic.CoverUrl(coverId, 300), true, 20).ConfigureAwait(false);
                if (Http.IsXml(response)) return false;
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    Storage.EnsureDirectory(store, path);
                    // Write to a temp name first, so a cut-off download never
                    // leaves a half file that IsCached would take for complete.
                    var temp = path + ".part";
                    using (var input = response.GetResponseStream())
                    using (var output = store.CreateFile(temp))
                    {
                        input.CopyTo(output);
                    }
                    if (store.FileExists(path)) store.DeleteFile(path);
                    store.MoveFile(temp, path);
                }
                return true;
            }
            catch (Exception)
            {
                Storage.Delete(path + ".part");
                return false;
            }
        }

        // Call on the UI thread. Returns null if there is no cover.
        // urgent: the cover the user is looking at right now (player, header).
        public static async Task<BitmapImage> LoadAsync(string coverId, int decodeWidth, bool urgent = false)
        {
            if (string.IsNullOrEmpty(coverId)) return null;
            if (AppSettings.CacheCovers || AppSettings.OfflineMode)
            {
                if (!await EnsureAsync(coverId, urgent)) return null;
                var image = new BitmapImage { DecodePixelWidth = decodeWidth };
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                using (var file = store.OpenFile(PlaylistStore.CoverPath(coverId), FileMode.Open, FileAccess.Read))
                {
                    image.SetSource(file);
                }
                return image;
            }
            return new BitmapImage(new Uri(Subsonic.CoverUrl(coverId, 300), UriKind.Absolute)) { DecodePixelWidth = decodeWidth };
        }
    }
}
