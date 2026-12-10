using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using AudioPlaybackAgent;
using Microsoft.Phone.BackgroundAudio;
using Microsoft.Phone.Controls;

namespace WpNavidrome
{
    public partial class MainPage : PhoneApplicationPage
    {
        const int AlbumsPivot = 1;
        const int SongsPivot = 2;
        const int OfflinePivot = 4;
        // Songs queued when a song of the full list starts: the list has
        // thousands, and the agent reads the whole queue on every song change.
        const int QueueWindow = 200;
        static readonly TimeSpan ServerCheckInterval = TimeSpan.FromHours(6);

        readonly ObservableCollection<CollectionItem> playlists = new ObservableCollection<CollectionItem>();
        List<Track> searchTracks = new List<Track>();
        List<TrackItem> searchItems = new List<TrackItem>();
        List<Track> offlineTracks = new List<Track>();
        List<TrackItem> offlineItems = new List<TrackItem>();
        List<Track> allSongs = new List<Track>();
        List<TrackItem> songItems = new List<TrackItem>();
        Dictionary<string, TrackItem> songItemsById = new Dictionary<string, TrackItem>();
        bool loaded;
        bool albumsLoaded, albumsLoading;
        bool songsLoaded, songsLoading;
        bool offlineDirty = true;
        bool settingCheckBox;

        public MainPage()
        {
            InitializeComponent();
            PlaylistList.ItemsSource = playlists;
            Library.Instance.Changed += OnLibraryChanged;
            DownloadManager.Instance.TrackChanged += OnTrackChanged;
            BackgroundAudioPlayer.Instance.PlayStateChanged += (s, e) => Ui.Run(UpdateNowPlaying);
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            UpdateNowPlaying();

            settingCheckBox = true;
            OfflineModeBox.IsChecked = AppSettings.OfflineMode;
            settingCheckBox = false;

            if (offlineDirty && MainPivot.SelectedIndex == OfflinePivot) RefreshOffline();

            if (!AppSettings.IsConfigured)
            {
                PlaylistMessage.Text = "Open the settings and enter your Navidrome server.";
                if (e.NavigationMode == NavigationMode.New)
                    NavigationService.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
                return;
            }
            if (!loaded || App.ReloadNeeded)
            {
                App.ReloadNeeded = false;
                await LoadPlaylistsAsync();
            }
        }

        async Task LoadPlaylistsAsync()
        {
            PlaylistMessage.Text = "loading...";
            PlaylistMessage.Visibility = Visibility.Visible;
            try
            {
                long t0 = DebugLog.Now;
                var lists = await Subsonic.GetPlaylistsAsync();
                DebugLog.Write("playlists: " + lists.Count + " fetched in " + (DebugLog.Now - t0) + " ms");
                playlists.Clear();
                foreach (var c in lists.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                {
                    var item = new CollectionItem(c, c.SongCount + " songs");
                    playlists.Add(item);
                    item.LoadCover(144);
                }
                loaded = true;
                UpdatePlaylistStatus();
                PlaylistMessage.Text = "no playlists on the server";
                PlaylistMessage.Visibility = playlists.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
            catch (Exception ex)
            {
                PlaylistMessage.Text = ex.Message;
            }
        }

        // "offline", "12 of 18 offline" under each playlist.
        void UpdatePlaylistStatus()
        {
            var counts = Library.Instance.All()
                .GroupBy(t => t.Source ?? "")
                .ToDictionary(g => g.Key, g => g.Count());
            foreach (var p in playlists)
            {
                int n;
                if (!counts.TryGetValue(p.Name, out n)) p.Status = "";
                else if (n >= p.Data.SongCount) p.Status = "offline";
                else p.Status = n + " of " + p.Data.SongCount + " offline";
            }
        }

        void OnLibraryChanged()
        {
            UpdatePlaylistStatus();
            foreach (var item in searchItems) item.Refresh();
            foreach (var item in songItems) item.Refresh();
            offlineDirty = true;
            if (MainPivot.SelectedIndex == OfflinePivot) RefreshOffline();
        }

        void OnTrackChanged(string id)
        {
            foreach (var item in searchItems.Where(i => i.Track.Id == id)) item.Refresh();
            TrackItem songItem;
            if (id != null && songItemsById.TryGetValue(id, out songItem)) songItem.Refresh();
        }

        void MainPivot_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            DebugLog.Write("main: pivot " + MainPivot.SelectedIndex);
            if (MainPivot.SelectedIndex == OfflinePivot && offlineDirty) RefreshOffline();
            if (!AppSettings.IsConfigured) return;
            if (MainPivot.SelectedIndex == AlbumsPivot && !albumsLoaded) LoadAlbumsAsync();
            if (MainPivot.SelectedIndex == SongsPivot && !songsLoaded) LoadSongsAsync();
        }

        // All albums as a cover grid, A to Z. Loaded the first time the
        // pivot opens; covers load only for tiles that come on screen.
        // Albums and songs show the list of the last visit at once from the
        // cache, then load the server list and show it only if it changed.
        async void LoadAlbumsAsync(bool force = false)
        {
            if (albumsLoading) return;
            albumsLoading = true;
            long t0 = DebugLog.Now;
            var cached = AppSettings.OfflineMode ? null : Subsonic.CachedAllAlbums();
            if (cached != null)
            {
                ShowAlbums(cached);
                DebugLog.Write("albums: " + cached.Count + " from cache in " + (DebugLog.Now - t0) + " ms");
                // The full list is megabytes: check the server at most every few hours,
                // or when the refresh button asks for it.
                var age = DateTime.Now - Subsonic.AlbumsCachedAt();
                if (!force && age < ServerCheckInterval)
                {
                    DebugLog.Write("albums: cache is " + (int)age.TotalMinutes + " min old, no server check");
                    albumsLoading = false;
                    return;
                }
            }
            else
            {
                AlbumMessage.Text = "loading albums...";
                AlbumMessage.Visibility = Visibility.Visible;
            }
            try
            {
                t0 = DebugLog.Now;
                var albums = await Subsonic.GetAllAlbumsAsync();
                long t1 = DebugLog.Now;
                if (cached != null && Same(cached, albums, a => a.Id + "|" + a.Name + "|" + a.Artist + "|" + a.CoverId))
                {
                    DebugLog.Write("albums: server unchanged, checked in " + (t1 - t0) + " ms");
                }
                else
                {
                    ShowAlbums(albums);
                    DebugLog.Write("albums: " + albums.Count + " from server in " + (t1 - t0) + " ms, shown in " + (DebugLog.Now - t1) + " ms");
                }
            }
            catch (Exception ex)
            {
                if (cached == null) AlbumMessage.Text = ex.Message;
                DebugLog.Write("albums: " + ex.Message);
            }
            albumsLoading = false;
        }

        void ShowAlbums(List<Collection> albums)
        {
            AlbumGrid.ItemsSource = Group<CollectionItem>.ByLetter(albums.Select(a => new CollectionItem(a, a.Artist)), i => i.Name);
            albumsLoaded = true;
            AlbumMessage.Text = "no albums on the server";
            AlbumMessage.Visibility = albums.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        static bool Same<T>(List<T> a, List<T> b, Func<T, string> key)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
                if (key(a[i]) != key(b[i])) return false;
            return true;
        }

        void AlbumGrid_ItemRealized(object sender, ItemRealizationEventArgs e)
        {
            if (e.ItemKind != LongListSelectorItemKind.Item) return;
            var item = e.Container.Content as CollectionItem;
            if (item != null) item.EnsureCover(220);
        }

        // All songs, A to Z by title.
        async void LoadSongsAsync(bool force = false)
        {
            if (songsLoading) return;
            songsLoading = true;
            long t0 = DebugLog.Now;
            var cached = AppSettings.OfflineMode ? null : Subsonic.CachedAllSongs();
            if (cached != null)
            {
                ShowSongs(cached);
                DebugLog.Write("songs: " + cached.Count + " from cache in " + (DebugLog.Now - t0) + " ms");
                // The full list is megabytes: check the server at most every few hours,
                // or when the refresh button asks for it.
                var age = DateTime.Now - Subsonic.SongsCachedAt();
                if (!force && age < ServerCheckInterval)
                {
                    DebugLog.Write("songs: cache is " + (int)age.TotalMinutes + " min old, no server check");
                    songsLoading = false;
                    return;
                }
            }
            else
            {
                SongMessage.Text = "loading songs...";
                SongMessage.Visibility = Visibility.Visible;
            }
            try
            {
                t0 = DebugLog.Now;
                var songs = await Subsonic.GetAllSongsAsync();
                long t1 = DebugLog.Now;
                if (cached != null && Same(cached, songs, t => t.Id + "|" + t.Title + "|" + t.Artist))
                {
                    DebugLog.Write("songs: server unchanged, checked in " + (t1 - t0) + " ms");
                }
                else
                {
                    ShowSongs(songs);
                    DebugLog.Write("songs: " + songs.Count + " from server in " + (t1 - t0) + " ms, shown in " + (DebugLog.Now - t1) + " ms");
                }
            }
            catch (Exception ex)
            {
                if (cached == null) SongMessage.Text = ex.Message;
                DebugLog.Write("songs: " + ex.Message);
            }
            songsLoading = false;
        }

        void ShowSongs(List<Track> songs)
        {
            var groups = Group<TrackItem>.ByLetter(songs.Select(t => new TrackItem(t, "", t.Artist)), i => i.Title);
            songItems = groups.SelectMany(g => g).ToList();
            allSongs = songItems.Select(i => i.Track).ToList();
            songItemsById = new Dictionary<string, TrackItem>();
            foreach (var i in songItems) songItemsById[i.Track.Id ?? ""] = i;
            AllSongList.ItemsSource = groups;
            songsLoaded = true;
            SongCountText.Text = songs.Count + " songs";
            ShuffleAllButton.Visibility = songs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SongMessage.Text = "no songs on the server";
            SongMessage.Visibility = songs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        void ShuffleAll_Click(object sender, RoutedEventArgs e)
        {
            var pool = AppSettings.OfflineMode ? allSongs.Where(t => Library.Instance.Has(t.Id)).ToList() : allSongs.ToList();
            var rng = new Random();
            var pick = pool.OrderBy(t => rng.Next()).Take(QueueWindow).ToList();
            if (Player.PlayList(pick, 0, false)) OpenPlayer();
        }

        void RefreshOffline()
        {
            long t0 = DebugLog.Now;
            offlineDirty = false;
            var all = Library.Instance.All();
            StorageText.Text = Storage.FormatBytes(Library.Instance.TotalBytes());
            StorageSub.Text = all.Count + " songs on the phone";

            OfflineGroups.ItemsSource = all
                .GroupBy(t => t.Source ?? "")
                .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(g =>
                {
                    var c = new Collection { Kind = "offline", Name = g.Key, CoverId = g.First().CoverId, SongCount = g.Count() };
                    var item = new CollectionItem(c, g.Count() + " songs · " + Storage.FormatBytes(g.Sum(t => t.Size)));
                    item.LoadCover(144);
                    return item;
                })
                .ToList();

            offlineTracks = all;
            offlineItems = all.Select(t => new TrackItem(t, "", t.Artist + " · " + t.Album)).ToList();
            OfflineSongs.ItemsSource = offlineItems;
            DebugLog.Write("offline: " + all.Count + " songs refreshed in " + (DebugLog.Now - t0) + " ms");
        }

        void Collection_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var item = ((FrameworkElement)sender).DataContext as CollectionItem;
            if (item == null) return;
            var c = item.Data;
            if (c.Kind == "offline")
            {
                var songs = Library.Instance.All().Where(t => (t.Source ?? "") == c.Name).ToList();
                if (Player.PlayList(songs, 0, false)) OpenPlayer();
                return;
            }
            NavigationService.Navigate(new Uri(
                "/PlaylistPage.xaml?kind=" + c.Kind +
                "&id=" + Uri.EscapeDataString(c.Id ?? "") +
                "&name=" + Uri.EscapeDataString(c.Name ?? "") +
                "&artist=" + Uri.EscapeDataString(c.Artist ?? "") +
                "&cover=" + Uri.EscapeDataString(c.CoverId ?? ""),
                UriKind.Relative));
        }

        async void Artist_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var item = ((FrameworkElement)sender).DataContext as CollectionItem;
            if (item == null) return;
            SearchMessage.Text = "loading albums...";
            SearchMessage.Visibility = Visibility.Visible;
            try
            {
                var albums = await Subsonic.GetArtistAlbumsAsync(item.Data.Id);
                ShowSearch(new List<Collection>(), albums, new List<Track>());
            }
            catch (Exception ex)
            {
                SearchMessage.Text = ex.Message;
            }
        }

        async void SearchBox_KeyUp(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            var query = SearchBox.Text.Trim();
            if (query.Length == 0) return;
            Focus(); // closes the keyboard
            SearchMessage.Text = "searching...";
            SearchMessage.Visibility = Visibility.Visible;
            try
            {
                if (AppSettings.OfflineMode)
                {
                    var songs = Library.Instance.All().Where(t =>
                        Contains(t.Title, query) || Contains(t.Artist, query) || Contains(t.Album, query)).ToList();
                    ShowSearch(new List<Collection>(), new List<Collection>(), songs);
                }
                else
                {
                    var result = await Subsonic.SearchAsync(query);
                    ShowSearch(result.Artists, result.Albums, result.Songs);
                }
            }
            catch (Exception ex)
            {
                SearchMessage.Text = ex.Message;
            }
        }

        static bool Contains(string text, string query)
        {
            return text != null && text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        void ShowSearch(List<Collection> artists, List<Collection> albums, List<Track> songs)
        {
            ArtistList.ItemsSource = artists.Select(a => new CollectionItem(a, "")).ToList();
            ArtistsHeader.Visibility = artists.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            var albumItems = albums.Select(a => new CollectionItem(a, a.Artist + " · " + a.SongCount + " songs")).ToList();
            foreach (var a in albumItems) a.LoadCover(144);
            AlbumList.ItemsSource = albumItems;
            AlbumsHeader.Visibility = albums.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            searchTracks = songs;
            searchItems = songs.Select(t => new TrackItem(t, "", t.Artist + " · " + t.Album)).ToList();
            SongList.ItemsSource = searchItems;
            SongsHeader.Visibility = songs.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            bool empty = artists.Count == 0 && albums.Count == 0 && songs.Count == 0;
            SearchMessage.Text = "nothing found";
            SearchMessage.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
        }

        void Track_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            if (Ui.IsInButton(e.OriginalSource)) return;
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item == null) return;

            int index = searchItems.IndexOf(item);
            int songIndex = index < 0 ? songItems.IndexOf(item) : -1;
            bool started;
            if (index >= 0) started = Player.PlayList(searchTracks, index, false);
            else if (songIndex >= 0) started = Player.PlayList(allSongs.Skip(songIndex).Take(QueueWindow).ToList(), 0, false);
            else started = Player.PlayList(offlineTracks, Math.Max(0, offlineItems.IndexOf(item)), false);
            if (started) OpenPlayer();
        }

        void TrackDownload_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            e.Handled = true; // do not also start the song under the icon
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item == null) return;
            DownloadManager.Instance.Enqueue(new[] { item.Track });
            item.Refresh();
        }

        void TrackDelete_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            e.Handled = true; // do not also start the song under the icon
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item == null) return;
            var answer = MessageBox.Show("Delete \"" + item.Title + "\" from the phone?", "delete", MessageBoxButton.OKCancel);
            if (answer != MessageBoxResult.OK) return;
            Library.Instance.Remove(new[] { item.Track.Id });
        }

        // Hold an offline group to delete all its songs from the phone.
        void Collection_Hold(object sender, System.Windows.Input.GestureEventArgs e)
        {
            var item = ((FrameworkElement)sender).DataContext as CollectionItem;
            if (item == null || item.Data.Kind != "offline") return;
            e.Handled = true;
            var songs = Library.Instance.All().Where(t => (t.Source ?? "") == item.Data.Name).ToList();
            if (songs.Count == 0) return;
            var answer = MessageBox.Show(
                "Delete all " + songs.Count + " songs of \"" + item.Data.Name + "\" from the phone?",
                "delete", MessageBoxButton.OKCancel);
            if (answer != MessageBoxResult.OK) return;
            Library.Instance.Remove(songs.Select(t => t.Id));
        }

        void OfflineMode_Changed(object sender, RoutedEventArgs e)
        {
            if (settingCheckBox) return;
            AppSettings.OfflineMode = OfflineModeBox.IsChecked == true;
            foreach (var item in searchItems) item.Refresh();
            foreach (var item in songItems) item.Refresh();
            var ignored = LoadPlaylistsAsync();
        }

        void UpdateNowPlaying()
        {
            var track = Player.CurrentAudio();
            if (track == null)
            {
                NowPlayingBar.Visibility = Visibility.Collapsed;
                return;
            }
            NowPlayingBar.Visibility = Visibility.Visible;
            NowTitle.Text = track.Title ?? "";
            bool local = track.Source != null && !track.Source.IsAbsoluteUri;
            NowArtist.Text = (track.Artist ?? "") + (local ? " · offline" : " · streaming");
            var icon = Player.State() == PlayState.Playing ? "pause" : "play";
            PlayPauseIcon.Source = new BitmapImage(new Uri("/Assets/Icons/" + icon + ".png", UriKind.Relative));
        }

        void NowPlaying_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            OpenPlayer();
        }

        void PlayPause_Click(object sender, RoutedEventArgs e)
        {
            Player.TogglePlay();
        }

        void Next_Click(object sender, RoutedEventArgs e)
        {
            BackgroundAudioPlayer.Instance.SkipNext();
        }

        void OpenPlayer()
        {
            NavigationService.Navigate(new Uri("/PlayerPage.xaml", UriKind.Relative));
        }

        async void Refresh_Click(object sender, EventArgs e)
        {
            if (MainPivot.SelectedIndex == AlbumsPivot) LoadAlbumsAsync(true);
            else if (MainPivot.SelectedIndex == SongsPivot) LoadSongsAsync(true);
            else await LoadPlaylistsAsync();
        }

        void Settings_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
        }
    }
}
