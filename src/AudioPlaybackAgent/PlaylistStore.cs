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
    // The play queue, shared between the app and the playback agent through a
    // file in isolated storage. Both processes see the same storage, a named
    // mutex keeps them from writing at the same time.
    public static class PlaylistStore
    {
        const string FileName = "nowplaying.xml";
        static readonly Mutex Lock = new Mutex(false, "WpNavidrome.NowPlaying");

        public static void Save(IList<Track> tracks, int index)
        {
            var doc = new XElement("queue",
                new XAttribute("index", index),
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
            index = 0;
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
        // or null at the end. Songs with no local file and no stream URL
        // (offline mode) are skipped.
        public static AudioTrack Move(int delta)
        {
            int index;
            var tracks = Load(out index);
            for (int i = index + delta; i >= 0 && i < tracks.Count; i += delta)
            {
                var audio = ToAudioTrack(tracks[i]);
                if (audio == null) continue;
                Save(tracks, i);
                return audio;
            }
            return null;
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
