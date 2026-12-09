using System;
using System.Collections.Generic;
using System.IO;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Text;
using System.Threading;
using System.Xml.Linq;
using Microsoft.Phone.BackgroundAudio;

namespace AudioPlaybackAgent
{
    public enum RepeatMode { Off, All, One }

    // The play queue, shared between the app and the playback agent through a
    // file in isolated storage. Both processes see the same storage, a named
    // mutex keeps them from writing at the same time.
    public static class PlaylistStore
    {
        const string FileName = "nowplaying.xml";
        const string ModeFile = "playmode.txt";
        static readonly Mutex Lock = new Mutex(false, "WpNavidrome.NowPlaying");
        static readonly Random Rng = new Random();

        // Repeat and shuffle, as "<repeat>;<shuffle>" in their own small file,
        // so the agent sees a change at once and a new queue keeps them.
        public static RepeatMode Repeat
        {
            get { return ReadMode().Item1; }
            set { WriteMode(value, Shuffle); }
        }

        public static bool Shuffle
        {
            get { return ReadMode().Item2; }
            set { WriteMode(Repeat, value); }
        }

        static Tuple<RepeatMode, bool> ReadMode()
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.FileExists(ModeFile)) return Tuple.Create(RepeatMode.Off, false);
                    using (var r = new StreamReader(store.OpenFile(ModeFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)))
                    {
                        var parts = r.ReadToEnd().Split(';');
                        int repeat;
                        int.TryParse(parts[0], out repeat);
                        return Tuple.Create((RepeatMode)Math.Max(0, Math.Min(2, repeat)), parts.Length > 1 && parts[1] == "1");
                    }
                }
            }
            catch (Exception)
            {
                return Tuple.Create(RepeatMode.Off, false);
            }
        }

        static void WriteMode(RepeatMode repeat, bool shuffle)
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                using (var w = new StreamWriter(store.CreateFile(ModeFile), Encoding.UTF8))
                {
                    w.Write((int)repeat + ";" + (shuffle ? "1" : "0"));
                }
            }
            catch (Exception)
            {
            }
        }

        // order: the song ids in the order before shuffling, so shuffle off
        // can put the queue back. Null when the queue is not shuffled.
        public static void Save(IList<Track> tracks, int index, IList<string> order = null)
        {
            var doc = new XElement("queue",
                new XAttribute("index", index),
                order != null ? new XAttribute("order", string.Join(",", order)) : null,
                tracks.Select(t => t.ToXml()));
            Lock.WaitOne();
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                using (var w = new StreamWriter(store.CreateFile(FileName), Encoding.UTF8))
                {
                    w.Write(doc.ToString());
                }
            }
            finally
            {
                Lock.ReleaseMutex();
            }
        }

        public static List<Track> Load(out int index)
        {
            List<string> order;
            return Load(out index, out order);
        }

        public static List<Track> Load(out int index, out List<string> order)
        {
            index = 0;
            order = null;
            Lock.WaitOne();
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.FileExists(FileName)) return new List<Track>();
                    using (var r = new StreamReader(store.OpenFile(FileName, FileMode.Open, FileAccess.Read)))
                    {
                        var doc = XElement.Parse(r.ReadToEnd());
                        index = (int?)doc.Attribute("index") ?? 0;
                        var o = (string)doc.Attribute("order");
                        if (!string.IsNullOrEmpty(o)) order = o.Split(',').ToList();
                        return doc.Elements("track").Select(Track.FromXml).ToList();
                    }
                }
            }
            catch (Exception)
            {
                return new List<Track>();
            }
            finally
            {
                Lock.ReleaseMutex();
            }
        }

        // Steps through the queue and returns the next song that can play,
        // or null at the end. With repeat all (or repeat one, when the user
        // skips) it wraps around. Songs with no local file and no stream URL
        // (offline mode) are skipped.
        public static AudioTrack Move(int delta)
        {
            int index;
            List<string> order;
            var tracks = Load(out index, out order);
            bool wrap = Repeat != RepeatMode.Off;
            int n = tracks.Count;
            for (int step = 1; step <= n; step++)
            {
                int i = index + step * delta;
                if (wrap) i = ((i % n) + n) % n;
                else if (i < 0 || i >= n) break;
                var audio = ToAudioTrack(tracks[i]);
                if (audio == null) continue;
                Save(tracks, i, order);
                return audio;
            }
            return null;
        }

        // Turns shuffle on or off for the queue that is playing. On: the
        // current song stays, the rest is mixed. Off: the original order
        // comes back, and the current song keeps playing.
        public static void SetShuffle(bool on)
        {
            Shuffle = on;
            int index;
            List<string> order;
            var tracks = Load(out index, out order);
            if (tracks.Count == 0) return;
            index = Math.Max(0, Math.Min(index, tracks.Count - 1));
            var current = tracks[index];
            if (on && order == null)
            {
                order = tracks.Select(t => t.Id).ToList();
                var rest = tracks.Where((t, i) => i != index).ToList();
                Mix(rest);
                rest.Insert(0, current);
                Save(rest, 0, order);
            }
            else if (!on && order != null)
            {
                var position = order.Select((id, i) => new { id, i })
                    .GroupBy(x => x.id).ToDictionary(g => g.Key ?? "", g => g.First().i);
                var sorted = tracks.OrderBy(t => { int p; return position.TryGetValue(t.Id ?? "", out p) ? p : int.MaxValue; }).ToList();
                Save(sorted, sorted.IndexOf(current), null);
            }
        }

        public static void Mix<T>(IList<T> list)
        {
            lock (Rng)
            {
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = Rng.Next(i + 1);
                    var tmp = list[i];
                    list[i] = list[j];
                    list[j] = tmp;
                }
            }
        }

        public static AudioTrack Current()
        {
            int index;
            var tracks = Load(out index);
            if (index < 0 || index >= tracks.Count) return null;
            return ToAudioTrack(tracks[index]);
        }

        public static AudioTrack ToAudioTrack(Track t)
        {
            Uri source = null;
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                string local = FindLocalFile(store, t.Id);
                if (local != null) source = new Uri(local, UriKind.Relative);
                else if (t.StreamUrl != null) source = new Uri(t.StreamUrl, UriKind.Absolute);
                if (source == null) return null;

                Uri art = null;
                string cover = CoverPath(t.CoverId);
                if (cover != null && store.FileExists(cover)) art = new Uri(cover, UriKind.Relative);

                return new AudioTrack(source, t.Title, t.Artist, t.Album, art, t.Id, EnabledPlayerControls.All);
            }
        }

        // Downloads are saved as Music/<id>.<ext>; the extension depends on
        // whether the server converted the file.
        public static string FindLocalFile(IsolatedStorageFile store, string id)
        {
            if (string.IsNullOrEmpty(id) || !store.DirectoryExists("Music")) return null;
            var names = store.GetFileNames("Music/" + id + ".*");
            return names.Length > 0 ? "Music/" + names[0] : null;
        }

        public static string CoverPath(string coverId)
        {
            if (string.IsNullOrEmpty(coverId)) return null;
            var sb = new StringBuilder("Covers/");
            foreach (char c in coverId) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '_' ? c : '_');
            return sb.Append(".jpg").ToString();
        }
    }
}
