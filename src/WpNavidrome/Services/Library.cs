using System;
using System.Collections.Generic;
using System.IO.IsolatedStorage;
using System.Linq;
using System.Xml.Linq;
using AudioPlaybackAgent;

namespace WpNavidrome
{
    // Index of the songs that are on the phone. The files themselves are
    // Music/<id>.<ext>; this keeps title, artist, size and source for the
    // offline page and for playing without network.
    public class Library
    {
        public static readonly Library Instance = new Library();

        const string FileName = "library.xml";
        readonly Dictionary<string, Track> items = new Dictionary<string, Track>();
        // Songs that also have a copy in the phone's music library.
        readonly HashSet<string> inSystem = new HashSet<string>();

        // Raised on the UI thread after any change.
        public event Action Changed;

        Library()
        {
            var xml = Storage.ReadText(FileName);
            if (xml == null) return;
            try
            {
                var root = XElement.Parse(xml);
                foreach (var t in root.Elements("track").Select(Track.FromXml))
                    items[t.Id] = t;
                foreach (var id in root.Elements("system").Select(e => (string)e.Attribute("id")))
                    if (id != null) inSystem.Add(id);
            }
            catch (Exception)
            {
                // A broken index only loses the list, the files stay.
            }
        }

        public bool Has(string id)
        {
            lock (items) return id != null && items.ContainsKey(id);
        }

        public List<Track> All()
        {
            lock (items) return items.Values.OrderByDescending(t => t.Added).ToList();
        }

        public bool IsInSystem(string id)
        {
            lock (items) return id != null && inSystem.Contains(id);
        }

        public void MarkInSystem(string id)
        {
            lock (items)
            {
                inSystem.Add(id);
                Save();
            }
        }

        // Songs on the phone without a copy in the music library yet.
        public List<Track> NotInSystem()
        {
            lock (items) return items.Values.Where(t => !inSystem.Contains(t.Id)).OrderBy(t => t.Added).ToList();
        }

        public long TotalBytes()
        {
            lock (items) return items.Values.Sum(t => t.Size);
        }

        public void Add(Track track, long size)
        {
            lock (items)
            {
                track.Added = DateTime.Now;
                track.Size = size;
                items[track.Id] = track;
                Save();
            }
            RaiseChanged();
        }

        // Deletes the songs, their lyrics and their music library copies.
        // Call it on the UI thread (the music library needs it).
        public void Remove(IEnumerable<string> ids)
        {
            var systemCopies = new List<Track>();
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            lock (items)
            {
                foreach (var id in ids.ToList())
                {
                    var file = PlaylistStore.FindLocalFile(store, id);
                    if (file != null) store.DeleteFile(file);
                    var lyrics = Subsonic.LyricsPath(id);
                    if (store.FileExists(lyrics)) store.DeleteFile(lyrics);
                    Track t;
                    if (inSystem.Remove(id) && items.TryGetValue(id, out t)) systemCopies.Add(t);
                    items.Remove(id);
                }
                Save();
            }
            foreach (var t in systemCopies) SystemMusic.Delete(t);
            RaiseChanged();
        }

        void Save()
        {
            Storage.WriteText(FileName, new XElement("library",
                items.Values.Select(t => t.ToXml()),
                inSystem.Select(id => new XElement("system", new XAttribute("id", id)))).ToString());
        }

        void RaiseChanged()
        {
            Ui.Run(() =>
            {
                var handler = Changed;
                if (handler != null) handler();
            });
        }
    }
}
