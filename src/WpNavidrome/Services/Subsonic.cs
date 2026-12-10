using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Xml.Linq;
using AudioPlaybackAgent;

namespace WpNavidrome
{
    public class SubsonicException : Exception
    {
        public SubsonicException(string message) : base(message) { }
    }

    // A playlist, an album or an artist, as shown in lists.
    public class Collection
    {
        public string Kind;      // "playlist", "album" or "artist"
        public string Id;
        public string Name;
        public string Artist;
        public string CoverId;
        public int SongCount;
    }

    public class SearchResult
    {
        public List<Collection> Artists = new List<Collection>();
        public List<Collection> Albums = new List<Collection>();
        public List<Track> Songs = new List<Track>();
    }

    // Client for the Subsonic API that Navidrome implements. Answers are XML
    // (the default format), parsed with LINQ to XML, so no extra libraries.
    // Every successful answer is cached, so lists still open without network.
    // One line of lyrics. StartMs is -1 when the lyrics are not synced.
    public class LyricLine
    {
        public int StartMs { get; set; }
        public string Text { get; set; }
    }

    // Lyrics and where they came from: "server" or "phone" (saved with a download).
    public class LyricsResult
    {
        public List<LyricLine> Lines;
        public string Source;
        public bool Synced { get { return Lines != null && Lines.Any(l => l.StartMs >= 0); } }
    }

    public static class Subsonic
    {
        const string ApiVersion = "1.16.1";
        const string ClientName = "wpnavidrome";
        static readonly XNamespace Ns = "http://subsonic.org/restapi";
        static readonly Random Rng = new Random();

        static string Escape(string s)
        {
            return Uri.EscapeDataString(s ?? "");
        }

        // Token auth: t = md5(password + salt), a new salt per request. The
        // salt also keeps Windows Phone from serving GET answers from its cache.
        static string Auth()
        {
            string salt;
            lock (Rng) salt = Rng.Next().ToString("x8") + Rng.Next().ToString("x8");
            var token = Md5.HexOf(AppSettings.Password + salt);
            return "u=" + Escape(AppSettings.User) + "&t=" + token + "&s=" + salt + "&v=" + ApiVersion + "&c=" + ClientName;
        }

        public static string Url(string method, params string[] args)
        {
            var sb = new StringBuilder(AppSettings.ServerUrl);
            sb.Append("/rest/").Append(method).Append('?').Append(Auth());
            for (int i = 0; i + 1 < args.Length; i += 2)
                sb.Append('&').Append(args[i]).Append('=').Append(Escape(args[i + 1]));
            return sb.ToString();
        }

        static string CachePath(string method, string[] args)
        {
            return "Cache/" + Md5.HexOf(AppSettings.ServerUrl + "|" + method + "|" + string.Join("|", args)) + ".xml";
        }

        public static async Task<XElement> CallAsync(string method, params string[] args)
        {
            var cache = CachePath(method, args);
            if (!AppSettings.OfflineMode)
            {
                try
                {
                    long t0 = DebugLog.Now;
                    var xml = await Http.GetStringAsync(Url(method, args), 20);
                    long t1 = DebugLog.Now;
                    var root = XElement.Parse(xml);
                    Check(root);
                    long t2 = DebugLog.Now;
                    Storage.WriteText(cache, xml);
                    DebugLog.Write("api " + method + " " + string.Join(",", args) + ": " + xml.Length / 1024 + " KB, net "
                        + (t1 - t0) + " ms, parse " + (t2 - t1) + " ms, cache " + (DebugLog.Now - t2) + " ms");
                    return root;
                }
                catch (SubsonicException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    var cached = Storage.ReadText(cache);
                    DebugLog.Write("api " + method + " failed: " + ex.Message + (cached != null ? ", cache used" : ""));
                    if (cached != null) return XElement.Parse(cached);
                    throw new SubsonicException("no connection to the server (" + ex.Message + ")");
                }
            }
            var offline = Storage.ReadText(cache);
            if (offline == null) throw new SubsonicException("not available offline");
            return XElement.Parse(offline);
        }

        static void Check(XElement root)
        {
            if ((string)root.Attribute("status") == "ok") return;
            var error = root.Element(Ns + "error");
            throw new SubsonicException(error != null ? (string)error.Attribute("message") : "the server sent an error");
        }

        public static async Task PingAsync()
        {
            // Never from cache: this is the connection test.
            var xml = await Http.GetStringAsync(Url("ping"), 15);
            Check(XElement.Parse(xml));
        }

        public static async Task<List<Collection>> GetPlaylistsAsync()
        {
            var root = await CallAsync("getPlaylists");
            return root.Descendants(Ns + "playlist").Select(e => new Collection
            {
                Kind = "playlist",
                Id = (string)e.Attribute("id"),
                Name = (string)e.Attribute("name") ?? "",
                CoverId = (string)e.Attribute("coverArt"),
                SongCount = (int?)e.Attribute("songCount") ?? 0
            }).ToList();
        }

        public static async Task<List<Track>> GetSongsAsync(string kind, string id, string name)
        {
            if (kind == "playlist")
            {
                var root = await CallAsync("getPlaylist", "id", id);
                return root.Descendants(Ns + "entry").Select(e => ToTrack(e, name)).ToList();
            }
            var album = await CallAsync("getAlbum", "id", id);
            return album.Descendants(Ns + "song").Select(e => ToTrack(e, name)).ToList();
        }

        const int PageSize = 500;

        // getAlbumList2 returns at most 500 albums at a time.
        static string[] AlbumPage(int offset)
        {
            return new[] { "type", "alphabeticalByName", "size", PageSize.ToString(), "offset", offset.ToString() };
        }

        // Navidrome returns all songs for the query "" (two quote marks).
        static string[] SongPage(int offset)
        {
            return new[] { "query", "\"\"", "artistCount", "0", "albumCount", "0",
                "songCount", PageSize.ToString(), "songOffset", offset.ToString() };
        }

        // Every album on the server, page by page.
        public static async Task<List<Collection>> GetAllAlbumsAsync()
        {
            var all = new List<Collection>();
            for (int offset = 0; ; offset += PageSize)
            {
                var root = await CallAsync("getAlbumList2", AlbumPage(offset));
                var page = root.Descendants(Ns + "album").Select(ToAlbum).ToList();
                all.AddRange(page);
                if (page.Count < PageSize) return all;
            }
        }

        // Every song on the server, page by page.
        public static async Task<List<Track>> GetAllSongsAsync()
        {
            var all = new List<Track>();
            for (int offset = 0; ; offset += PageSize)
            {
                var root = await CallAsync("search3", SongPage(offset));
                var page = root.Descendants(Ns + "song").Select(e => ToTrack(e, "all songs")).ToList();
                all.AddRange(page);
                if (page.Count < PageSize) return all;
            }
        }

        // The album and song lists as they were last loaded, from the cache,
        // or null if a page is missing. The main page shows them at once and then
        // checks the server.
        public static List<Collection> CachedAllAlbums()
        {
            return CachedPages("getAlbumList2", AlbumPage, "album", ToAlbum);
        }

        // When the cached lists were last loaded from the server.
        public static DateTime AlbumsCachedAt()
        {
            return Storage.LastWrite(CachePath("getAlbumList2", AlbumPage(0)));
        }

        public static DateTime SongsCachedAt()
        {
            return Storage.LastWrite(CachePath("search3", SongPage(0)));
        }

        public static List<Track> CachedAllSongs()
        {
            return CachedPages("search3", SongPage, "song", e => ToTrack(e, "all songs"));
        }

        static List<T> CachedPages<T>(string method, Func<int, string[]> args, string element, Func<XElement, T> map)
        {
            var all = new List<T>();
            for (int offset = 0; ; offset += PageSize)
            {
                var text = Storage.ReadText(CachePath(method, args(offset)));
                if (text == null) return null;
                XElement root;
                try
                {
                    root = XElement.Parse(text);
                }
                catch (Exception)
                {
                    return null;
                }
                var page = root.Descendants(Ns + element).Select(map).ToList();
                all.AddRange(page);
                if (page.Count < PageSize) return all;
            }
        }

        public static async Task<List<Collection>> GetArtistAlbumsAsync(string artistId)
        {
            var root = await CallAsync("getArtist", "id", artistId);
            return root.Descendants(Ns + "album").Select(ToAlbum).ToList();
        }

        public static async Task<SearchResult> SearchAsync(string query)
        {
            var root = await CallAsync("search3", "query", query, "artistCount", "5", "albumCount", "5", "songCount", "30");
            var result = new SearchResult();
            result.Artists = root.Descendants(Ns + "artist").Select(e => new Collection
            {
                Kind = "artist",
                Id = (string)e.Attribute("id"),
                Name = (string)e.Attribute("name") ?? "",
                SongCount = (int?)e.Attribute("albumCount") ?? 0
            }).ToList();
            result.Albums = root.Descendants(Ns + "album").Select(ToAlbum).ToList();
            result.Songs = root.Descendants(Ns + "song").Select(e => ToTrack(e, "search")).ToList();
            return result;
        }

        // Lyrics of a song as lines, with where they came from. Synced lyrics
        // (from a .lrc file, a tag or a lyrics plugin) have a start time per
        // line; plain lyrics have StartMs = -1. Songs on the phone keep their
        // lyrics in Lyrics/<id>.lrc, so these also show offline. Returns null
        // if there are none.
        public static async Task<LyricsResult> GetLyricsForAsync(string songId, string artist, string title)
        {
            bool onPhone = Library.Instance.Has(songId);
            var saved = LoadSavedLyrics(songId);
            if (saved != null && (onPhone || AppSettings.OfflineMode)) return saved;

            var lines = await FetchLyricLinesAsync(songId, artist, title);
            if (lines == null) return saved;
            if (onPhone) SaveLyrics(songId, lines);
            return new LyricsResult { Lines = lines, Source = "server" };
        }

        // Called after a download, so the lyrics are on the phone with the song.
        public static async Task DownloadLyricsAsync(Track t)
        {
            try
            {
                var lines = await FetchLyricLinesAsync(t.Id, t.Artist, t.Title).ConfigureAwait(false);
                if (lines != null) SaveLyrics(t.Id, lines);
            }
            catch (Exception)
            {
                // A song without lyrics is fine.
            }
        }

        public static string LyricsPath(string songId)
        {
            return "Lyrics/" + Md5.HexOf(songId ?? "") + ".lrc";
        }

        static void SaveLyrics(string songId, List<LyricLine> lines)
        {
            var sb = new StringBuilder();
            foreach (var l in lines)
            {
                if (l.StartMs >= 0)
                    sb.Append('[').Append(l.StartMs / 60000).Append(':')
                      .Append((l.StartMs / 1000 % 60).ToString("00")).Append('.')
                      .Append((l.StartMs % 1000).ToString("000")).Append(']');
                sb.Append(l.Text).Append('\n');
            }
            Storage.WriteText(LyricsPath(songId), sb.ToString());
        }

        static LyricsResult LoadSavedLyrics(string songId)
        {
            if (string.IsNullOrEmpty(songId)) return null;
            var text = Storage.ReadText(LyricsPath(songId));
            if (string.IsNullOrEmpty(text)) return null;
            var lines = ParseLyricsText(text);
            return lines == null ? null : new LyricsResult { Lines = lines, Source = "phone" };
        }

        static async Task<List<LyricLine>> FetchLyricLinesAsync(string songId, string artist, string title)
        {
            if (!string.IsNullOrEmpty(songId))
            {
                // Two tries: through the tunnel a single request can fail, and
                // the old getLyrics below has no timing, so it is a last resort.
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    try
                    {
                        var root = await CallAsync("getLyricsBySongId", "id", songId).ConfigureAwait(false);
                        return LinesFromStructured(root);
                    }
                    catch (Exception)
                    {
                    }
                }
            }
            var text = await GetLyricsAsync(artist, title).ConfigureAwait(false);
            return text == null ? null : ParseLyricsText(text);
        }

        static List<LyricLine> LinesFromStructured(XElement root)
        {
            var sets = root.Descendants(Ns + "structuredLyrics").ToList();
            var set = sets.FirstOrDefault(s => (string)s.Attribute("synced") == "true") ?? sets.FirstOrDefault();
            if (set == null) return null;
            bool synced = (string)set.Attribute("synced") == "true";
            // LRC offset: positive shows the lines earlier.
            int offset = (int?)set.Attribute("offset") ?? 0;
            if (synced)
            {
                var lines = set.Elements(Ns + "line").Select(l => new LyricLine
                {
                    StartMs = l.Attribute("start") != null ? Math.Max(0, (int)(long)l.Attribute("start") - offset) : -1,
                    Text = CleanLyric(l.Value)
                }).OrderBy(l => l.StartMs).ToList();
                if (lines.Any(l => l.Text.Length > 0)) return lines;
            }
            // Marked unsynced, but the text may still be raw LRC.
            var raw = string.Join("\n", set.Elements(Ns + "line").Select(l => l.Value));
            return ParseLyricsText(raw);
        }

        // [mm:ss.xx] line times; also catches several times on one line.
        static readonly Regex LrcTime = new Regex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]");
        static readonly Regex LrcOffset = new Regex(@"^\s*\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase);
        // Enhanced LRC word times <mm:ss.xx> and leftover [ar:]-style tags.
        static readonly Regex WordTime = new Regex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>");
        static readonly Regex Spaces = new Regex(@"\s{2,}");

        static string CleanLyric(string s)
        {
            return Spaces.Replace(WordTime.Replace(s ?? "", " "), " ").Trim();
        }

        // Plain or LRC text into lines. LRC lines get their start time, so the
        // player can follow them even when the server sent them as plain text.
        static List<LyricLine> ParseLyricsText(string text)
        {
            var rawLines = text.Replace("\r", "").Split('\n');
            int offset = 0;
            var timed = new List<LyricLine>();
            foreach (var raw in rawLines)
            {
                var o = LrcOffset.Match(raw);
                if (o.Success) { int.TryParse(o.Groups[1].Value, out offset); continue; }
                var times = LrcTime.Matches(raw);
                if (times.Count == 0) continue;
                var words = CleanLyric(LrcTime.Replace(raw, ""));
                foreach (Match m in times)
                {
                    int min = int.Parse(m.Groups[1].Value), sec = int.Parse(m.Groups[2].Value), ms = 0;
                    var frac = m.Groups[3].Value;
                    if (frac.Length > 0) ms = int.Parse(frac) * (frac.Length == 1 ? 100 : frac.Length == 2 ? 10 : 1);
                    timed.Add(new LyricLine { StartMs = Math.Max(0, (min * 60 + sec) * 1000 + ms - offset), Text = words });
                }
            }
            if (timed.Count > 0) return timed.OrderBy(l => l.StartMs).ToList();

            var plain = rawLines
                .Where(s => !(s.TrimStart().StartsWith("[") && s.TrimEnd().EndsWith("]"))) // [ar:..] tags
                .Select(s => new LyricLine { StartMs = -1, Text = CleanLyric(s) })
                .ToList();
            return plain.Any(l => l.Text.Length > 0) ? plain : null;
        }

        public static async Task<string> GetLyricsAsync(string artist, string title)
        {
            var root = await CallAsync("getLyrics", "artist", artist ?? "", "title", title ?? "");
            var lyrics = root.Descendants(Ns + "lyrics").FirstOrDefault();
            var text = lyrics != null ? lyrics.Value.Trim() : "";
            return text.Length > 0 ? text : null;
        }

        static Collection ToAlbum(XElement e)
        {
            return new Collection
            {
                Kind = "album",
                Id = (string)e.Attribute("id"),
                Name = (string)e.Attribute("name") ?? (string)e.Attribute("title") ?? "",
                Artist = (string)e.Attribute("artist") ?? "",
                CoverId = (string)e.Attribute("coverArt"),
                SongCount = (int?)e.Attribute("songCount") ?? 0
            };
        }

        static Track ToTrack(XElement e, string source)
        {
            var t = new Track
            {
                Id = (string)e.Attribute("id"),
                Title = (string)e.Attribute("title") ?? "",
                Artist = (string)e.Attribute("artist") ?? "",
                Album = (string)e.Attribute("album") ?? "",
                CoverId = (string)e.Attribute("coverArt"),
                Suffix = ((string)e.Attribute("suffix") ?? "").ToLowerInvariant(),
                Duration = (int?)e.Attribute("duration") ?? 0,
                Size = (long?)e.Attribute("size") ?? 0,
                Source = source
            };
            // No StreamUrl here: signing a URL costs an MD5 of the password, and
            // the full song list has thousands of songs. Player.PlayList adds the
            // URL for the songs that go into the queue.
            return t;
        }

        // Formats the phone plays natively.
        public static bool IsPlayable(string suffix)
        {
            return suffix == "mp3" || suffix == "m4a" || suffix == "aac" || suffix == "wma";
        }

        static string[] Mp3Args(string id)
        {
            return new[] { "id", id, "format", "mp3", "maxBitRate", AppSettings.MaxBitRate.ToString(), "estimateContentLength", "true" };
        }

        public static string StreamUrl(Track t)
        {
            // Formats the phone plays natively stream untouched at 320, or as
            // MP3 at the chosen cap below that. Never send maxBitRate without
            // format: Navidrome then transcodes to its default, Opus, which the
            // phone cannot decode, so playback stays silent.
            if (IsPlayable(t.Suffix))
                return AppSettings.MaxBitRate < 320 ? Url("stream", Mp3Args(t.Id)) : Url("stream", "id", t.Id);
            return AppSettings.ConvertToMp3 ? Url("stream", Mp3Args(t.Id)) : null;
        }

        // Returns null if the song cannot play on the phone and conversion is off.
        public static string DownloadUrl(Track t, out string extension)
        {
            if (IsPlayable(t.Suffix))
            {
                extension = t.Suffix;
                return Url("download", "id", t.Id);
            }
            extension = "mp3";
            return AppSettings.ConvertToMp3 ? Url("stream", Mp3Args(t.Id)) : null;
        }

        public static string CoverUrl(string coverId, int size)
        {
            return Url("getCoverArt", "id", coverId, "size", size.ToString());
        }
    }
}
