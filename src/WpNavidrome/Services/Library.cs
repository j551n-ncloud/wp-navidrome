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

        // Raised on the UI thread after any change.
        public event Action Changed;

        Library()
        {
            var xml = Storage.ReadText(FileName);
            if (xml == null) return;
            try
            {
                foreach (var t in XElement.Parse(xml).Elements("track").Select(Track.FromXml))
                    items[t.Id] = t;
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

        public void Remove(IEnumerable<string> ids)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            lock (items)
            {
                foreach (var id in ids.ToList())
                {
                    var file = PlaylistStore.FindLocalFile(store, id);
                    if (file != null) store.DeleteFile(file);
                    items.Remove(id);
                }
                Save();
            }
            RaiseChanged();
        }

        void Save()
        {
            Storage.WriteText(FileName, new XElement("library", items.Values.Select(t => t.ToXml())).ToString());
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
