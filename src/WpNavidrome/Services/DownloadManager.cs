using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.IsolatedStorage;
using System.Threading.Tasks;
using AudioPlaybackAgent;
using Microsoft.Phone.Net.NetworkInformation;
using Microsoft.Phone.Shell;

namespace WpNavidrome
{
    // Downloads songs one after another into Music/<id>.<ext>, with their
    // lyrics, and copies them into the phone's music library if that is on.
    // Runs while the
    // app is open; with idle detection off it also keeps going when the
    // screen locks. Songs in a format the phone cannot play are fetched as
    // MP3 through the server's transcoder.
    public class DownloadManager : INotifyPropertyChanged
    {
        public static readonly DownloadManager Instance = new DownloadManager();

        readonly Queue<Track> queue = new Queue<Track>();
        readonly HashSet<string> queued = new HashSet<string>();
        bool running;
        bool paused;
        int batchDone;
        int batchTotal;
        int failed;

        DownloadManager()
        {
            Status = "";
        }

        public event PropertyChangedEventHandler PropertyChanged;
        // Raised on the UI thread with the id of a song whose state changed.
        public event Action<string> TrackChanged;

        public string CurrentId { get; private set; }
        public int CurrentPercent { get; private set; }
        public string Status { get; private set; }
        public double Progress { get; private set; }
        public bool IsActive { get { return running || paused && QueueCount > 0; } }
        public bool IsPaused { get { return paused; } }

        int QueueCount
        {
            get { lock (queue) return queue.Count; }
        }

        public bool IsQueued(string id)
        {
            lock (queue) return id != null && queued.Contains(id);
        }

        public void Enqueue(IEnumerable<Track> tracks)
        {
            lock (queue)
            {
                if (batchTotal == 0) failed = 0;
                foreach (var t in tracks)
                {
                    if (t.Id == null || queued.Contains(t.Id) || Library.Instance.Has(t.Id)) continue;
                    if (!Subsonic.IsPlayable(t.Suffix) && !AppSettings.ConvertToMp3) continue;
                    queue.Enqueue(t);
                    queued.Add(t.Id);
                    batchTotal++;
                }
            }
            UpdateStatus();
            if (!running && !paused) Start();
        }

        public void Pause()
        {
            paused = true;
            UpdateStatus();
        }

        public void Resume()
        {
            paused = false;
            if (!running) Start();
            UpdateStatus();
        }

        public void Cancel()
        {
            lock (queue)
            {
                queue.Clear();
                queued.Clear();
            }
            paused = false;
            UpdateStatus();
        }

        void Start()
        {
            if (QueueCount == 0) return;
            running = true;
            try
            {
                // Keep running under the lock screen. Windows Phone does not
                // allow switching this back on until the app restarts.
                PhoneApplicationService.Current.ApplicationIdleDetectionMode = IdleDetectionMode.Disabled;
            }
            catch (InvalidOperationException)
            {
            }
            Task.Run(() => LoopAsync());
        }

        // Copies into the phone's music library wait until all downloads are done:
        // a copy runs on the UI thread and took seconds per song between downloads.
        readonly Queue<KeyValuePair<Track, string>> libraryCopies = new Queue<KeyValuePair<Track, string>>();
        bool copying;

        async Task CopyToLibraryAsync()
        {
            lock (libraryCopies)
            {
                if (copying) return;
                copying = true;
            }
            try
            {
                while (true)
                {
                    KeyValuePair<Track, string> next;
                    lock (queue) if (queue.Count > 0) return; // downloads first, the loop calls again
                    lock (libraryCopies)
                    {
                        if (libraryCopies.Count == 0) return;
                        next = libraryCopies.Dequeue();
                    }
                    await Task.Delay(300).ConfigureAwait(false); // keep the app responsive between copies
                    long t0 = DebugLog.Now;
                    if (await SystemMusic.SaveAsync(next.Key, next.Value).ConfigureAwait(false))
                        Library.Instance.MarkInSystem(next.Key.Id);
                    DebugLog.Write("download: library copy of " + next.Key.Title + " in " + (DebugLog.Now - t0) + " ms");
                }
            }
            finally
            {
                lock (libraryCopies) copying = false;
            }
        }

        async Task LoopAsync()
        {
            try
            {
                while (true)
                {
                    Track t;
                    lock (queue)
                    {
                        if (paused || queue.Count == 0) break;
                        t = queue.Peek();
                    }

                    if (AppSettings.OnlyWifi && !IsOnWifi())
                    {
                        paused = true;
                        Status = "waiting for Wi-Fi, tap resume when connected";
                        Raise(null);
                        break;
                    }

                    CurrentId = t.Id;
                    CurrentPercent = 0;
                    UpdateStatus();
                    Raise(t.Id);

                    bool ok;
                    try
                    {
                        await DownloadOneAsync(t).ConfigureAwait(false);
                        ok = true;
                    }
                    catch (Exception)
                    {
                        ok = false;
                    }

                    lock (queue)
                    {
                        queue.Dequeue();
                        queued.Remove(t.Id);
                        batchDone++;
                        if (!ok) failed++;
                    }
                    CurrentId = null;
                    Raise(t.Id);
                }
            }
            finally
            {
                running = false;
                lock (queue)
                {
                    if (queue.Count == 0)
                    {
                        batchDone = 0;
                        batchTotal = 0;
                    }
                }
                if (!paused) UpdateStatus();
                var copies = CopyToLibraryAsync();
            }
        }

        static bool IsOnWifi()
        {
            // Blocking call, but LoopAsync runs on a worker thread.
            var type = NetworkInterface.NetworkInterfaceType;
            return type == NetworkInterfaceType.Wireless80211 || type == NetworkInterfaceType.Ethernet;
        }

        async Task DownloadOneAsync(Track t)
        {
            string extension;
            var url = Subsonic.DownloadUrl(t, out extension);
            if (url == null) throw new NotSupportedException("format not supported");

            long t0 = DebugLog.Now;
            var response = await Http.GetAsync(url, false, 30).ConfigureAwait(false);
            if (Http.IsXml(response)) throw new IOException("the server sent an error instead of the file");

            long total = response.ContentLength;
            long written = 0;
            string temp = "Temp/" + t.Id + ".part";
            string target = "Music/" + t.Id + "." + extension;

            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                Storage.EnsureDirectory(store, temp);
                Storage.EnsureDirectory(store, target);
                using (var input = response.GetResponseStream())
                using (var output = store.CreateFile(temp))
                {
                    var buffer = new byte[64 * 1024];
                    int read, lastPercent = -1;
                    while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        output.Write(buffer, 0, read);
                        written += read;
                        if (total > 0)
                        {
                            int percent = (int)Math.Min(99, written * 100 / total);
                            if (percent != lastPercent)
                            {
                                lastPercent = percent;
                                CurrentPercent = percent;
                                Raise(t.Id);
                            }
                        }
                    }
                }
                if (written == 0)
                {
                    store.DeleteFile(temp);
                    throw new IOException("empty file");
                }
                var old = PlaylistStore.FindLocalFile(store, t.Id);
                if (old != null) store.DeleteFile(old);
                store.MoveFile(temp, target);
            }

            long t1 = DebugLog.Now;
            Library.Instance.Add(t, written);
            if (AppSettings.CacheCovers || AppSettings.SaveToMusicLibrary)
                await CoverCache.EnsureAsync(t.CoverId).ConfigureAwait(false);
            long t2 = DebugLog.Now;
            await Subsonic.DownloadLyricsAsync(t).ConfigureAwait(false);
            DebugLog.Write("download: " + t.Title + ", " + written / 1024 + " KB in " + (t1 - t0) + " ms, cover "
                + (t2 - t1) + " ms, lyrics " + (DebugLog.Now - t2) + " ms");
            if (AppSettings.SaveToMusicLibrary)
                lock (libraryCopies) libraryCopies.Enqueue(new KeyValuePair<Track, string>(t, target));
        }

        void UpdateStatus()
        {
            int done, total, left;
            lock (queue)
            {
                done = batchDone;
                total = batchTotal;
                left = queue.Count;
            }
            if (total == 0) Status = failed > 0 ? failed + " downloads failed" : "";
            else if (paused) Status = "paused, " + left + " songs left";
            else Status = "downloading " + Math.Min(done + 1, total) + " of " + total + (failed > 0 ? ", " + failed + " failed" : "");
            Progress = total == 0 ? 0 : (double)done / total;
            Raise(null);
        }

        void Raise(string trackId)
        {
            Ui.Run(() =>
            {
                var handler = PropertyChanged;
                if (handler != null) handler(this, new PropertyChangedEventArgs(""));
                var changed = TrackChanged;
                if (trackId != null && changed != null) changed(trackId);
            });
        }
    }
}
