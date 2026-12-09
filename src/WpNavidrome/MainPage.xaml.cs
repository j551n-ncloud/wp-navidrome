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
        const int OfflinePivot = 2;

        readonly ObservableCollection<CollectionItem> playlists = new ObservableCollection<CollectionItem>();
        List<Track> searchTracks = new List<Track>();
        List<TrackItem> searchItems = new List<TrackItem>();
        List<Track> offlineTracks = new List<Track>();
        List<TrackItem> offlineItems = new List<TrackItem>();
        bool loaded;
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
                var lists = await Subsonic.GetPlaylistsAsync();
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
            offlineDirty = true;
            if (MainPivot.SelectedIndex == OfflinePivot) RefreshOffline();
        }

        void OnTrackChanged(string id)
        {
            foreach (var item in searchItems.Where(i => i.Track.Id == id)) item.Refresh();
        }

        void MainPivot_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (MainPivot.SelectedIndex == OfflinePivot && offlineDirty) RefreshOffline();
        }

        void RefreshOffline()
        {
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
            bool started = index >= 0
                ? Player.PlayList(searchTracks, index, false)
                : Player.PlayList(offlineTracks, Math.Max(0, offlineItems.IndexOf(item)), false);
            if (started) OpenPlayer();
        }

        void TrackDownload_Click(object sender, RoutedEventArgs e)
        {
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item == null) return;
            DownloadManager.Instance.Enqueue(new[] { item.Track });
            item.Refresh();
        }

        void TrackDelete_Click(object sender, RoutedEventArgs e)
        {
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
            await LoadPlaylistsAsync();
        }

        void Settings_Click(object sender, EventArgs e)
        {
            NavigationService.Navigate(new Uri("/SettingsPage.xaml", UriKind.Relative));
        }
    }
}
