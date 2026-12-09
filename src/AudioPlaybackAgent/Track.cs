using System;
using System.Xml.Linq;

namespace AudioPlaybackAgent
{
    // One song as the app and the playback agent both see it. Lives in the
    // agent project because the agent runs in its own process and can only
    // use its own assembly; the app references this project.
    public class Track
    {
        public string Id;
        public string Title;
        public string Artist;
        public string Album;
        public string CoverId;
        public string Suffix;
        public int Duration;
        public long Size;
        // Absolute stream URL with auth, used when the song is not on the phone.
        public string StreamUrl;
        // Playlist or album the song was downloaded from, for the offline page.
        public string Source;
        public DateTime Added;

        public XElement ToXml()
        {
            return new XElement("track",
                new XAttribute("id", Id ?? ""),
                new XAttribute("title", Title ?? ""),
                new XAttribute("artist", Artist ?? ""),
                new XAttribute("album", Album ?? ""),
                new XAttribute("cover", CoverId ?? ""),
                new XAttribute("suffix", Suffix ?? ""),
                new XAttribute("duration", Duration),
                new XAttribute("size", Size),
                new XAttribute("stream", StreamUrl ?? ""),
                new XAttribute("source", Source ?? ""),
                new XAttribute("added", Added.Ticks));
        }

        public static Track FromXml(XElement e)
        {
            return new Track
            {
                Id = (string)e.Attribute("id"),
                Title = (string)e.Attribute("title") ?? "",
                Artist = (string)e.Attribute("artist") ?? "",
                Album = (string)e.Attribute("album") ?? "",
                CoverId = NullIfEmpty((string)e.Attribute("cover")),
                Suffix = (string)e.Attribute("suffix") ?? "",
                Duration = (int?)e.Attribute("duration") ?? 0,
                Size = (long?)e.Attribute("size") ?? 0,
                StreamUrl = NullIfEmpty((string)e.Attribute("stream")),
                Source = (string)e.Attribute("source") ?? "",
                Added = new DateTime((long?)e.Attribute("added") ?? 0)
            };
        }

        static string NullIfEmpty(string s)
        {
            return string.IsNullOrEmpty(s) ? null : s;
        }
    }
}
