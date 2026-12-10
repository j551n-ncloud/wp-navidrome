using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Navigation;
using AudioPlaybackAgent;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Shell;

namespace WpNavidrome
{
    // One playlist or album: play, download, remove from the phone.
    public partial class PlaylistPage : PhoneApplicationPage
    {
        string kind, id, name, artist, coverId;
        List<Track> tracks = new List<Track>();
        List<TrackItem> items = new List<TrackItem>();
        bool loaded;

        public PlaylistPage()
        {
            InitializeComponent();
        }

        string Query(string key)
        {
            string value;
            return NavigationContext.QueryString.TryGetValue(key, out value) ? value : "";
        }

        protected override async void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            DownloadManager.Instance.PropertyChanged += OnDownloadsChanged;
            DownloadManager.Instance.TrackChanged += OnTrackChanged;
            Library.Instance.Changed += OnLibraryChanged;
            UpdateDownloadPanel();
            foreach (var item in items) item.Refresh();
            if (loaded) return;

            kind = Query("kind");
            id = Query("id");
            name = Query("name");
            artist = Query("artist");
            coverId = Query("cover");
            KindText.Text = kind == "album" ? "NAVIDROME · ALBUM" : "NAVIDROME · PLAYLIST";
            TitleText.Text = name;
            LoadCover(coverId);

            Message.Text = "loading...";
            try
            {
                tracks = await Subsonic.GetSongsAsync(kind, id, name);
            }
            catch (Exception ex)
            {
                // No server and no cached copy: show what is on the phone.
                tracks = Library.Instance.All().Where(t => t.Source == name).ToList();
                if (tracks.Count == 0)
                {
                    Message.Text = ex.Message;
                    return;
                }
            }
            loaded = true;
            Message.Text = tracks.Count == 0 ? "no songs" : "";
            Message.Visibility = tracks.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            int minutes = tracks.Sum(t => t.Duration) / 60;
            var length = minutes >= 60 ? (minutes / 60) + " h " + (minutes % 60) + " min" : minutes + " min";
            SubText.Text = (kind == "album" && artist.Length > 0 ? artist + " · " : "") + tracks.Count + " songs · " + length;

            items = tracks.Select((t, i) => new TrackItem(t, (i + 1).ToString(), kind == "album" ? "" : t.Artist)).ToList();
            TrackList.ItemsSource = items;

            if (string.IsNullOrEmpty(coverId) && tracks.Count > 0) LoadCover(tracks[0].CoverId);
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            DownloadManager.Instance.PropertyChanged -= OnDownloadsChanged;
            DownloadManager.Instance.TrackChanged -= OnTrackChanged;
            Library.Instance.Changed -= OnLibraryChanged;
        }

        async void LoadCover(string cover)
        {
            if (string.IsNullOrEmpty(cover)) return;
            try
            {
                var image = await CoverCache.LoadAsync(cover, 224, true);
                if (image != null) CoverImage.Source = image;
            }
            catch (Exception)
            {
            }
        }

        void OnDownloadsChanged(object sender, PropertyChangedEventArgs e)
        {
            UpdateDownloadPanel();
        }

        void OnTrackChanged(string trackId)
        {
            foreach (var item in items.Where(i => i.Track.Id == trackId)) item.Refresh();
        }

        void OnLibraryChanged()
        {
            foreach (var item in items) item.Refresh();
        }

        void UpdateDownloadPanel()
        {
            var downloads = DownloadManager.Instance;
            DownloadPanel.Visibility = downloads.Status.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            DownloadText.Text = downloads.Status ?? "";
            DownloadBar.Value = downloads.Progress;

            if (ApplicationBar == null || ApplicationBar.Buttons.Count < 2) return;
            var button = (ApplicationBarIconButton)ApplicationBar.Buttons[1];
            button.IconUri = new Uri(downloads.IsPaused ? "/Assets/Icons/download.png" : "/Assets/Icons/pause.png", UriKind.Relative);
            button.Text = downloads.IsPaused ? "resume dl" : "pause dl";
        }

        void Play(int index, bool shuffle)
        {
            if (Player.PlayList(tracks, index, shuffle))
                NavigationService.Navigate(new Uri("/PlayerPage.xaml", UriKind.Relative));
        }

        void PlayAll_Click(object sender, RoutedEventArgs e)
        {
            Play(0, false);
        }

        void Shuffle_Click(object sender, EventArgs e)
        {
            Play(0, true);
        }

        void DownloadAll_Click(object sender, RoutedEventArgs e)
        {
            if (AppSettings.OfflineMode)
            {
                MessageBox.Show("Turn off offline mode to download.", "offline mode", MessageBoxButton.OK);
                return;
            }
            DownloadManager.Instance.Enqueue(tracks);
            foreach (var item in items) item.Refresh();
        }

        void PauseDownloads_Click(object sender, EventArgs e)
        {
            var downloads = DownloadManager.Instance;
            if (downloads.IsPaused) downloads.Resume();
            else downloads.Pause();
        }

        void Remove_Click(object sender, EventArgs e)
        {
            var onPhone = tracks.Where(t => Library.Instance.Has(t.Id)).ToList();
            if (onPhone.Count == 0) return;
            var answer = MessageBox.Show(
                "Remove " + onPhone.Count + " songs of \"" + name + "\" from the phone? They stay on the server.",
                "remove offline copies", MessageBoxButton.OKCancel);
            if (answer != MessageBoxResult.OK) return;
            Library.Instance.Remove(onPhone.Select(t => t.Id));
        }

        void Track_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            if (Ui.IsInButton(e.OriginalSource)) return;
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item != null) Play(items.IndexOf(item), false);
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

        void TrackDownload_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            e.Handled = true; // do not also start the song under the icon
            var item = ((FrameworkElement)sender).DataContext as TrackItem;
            if (item == null) return;
            DownloadManager.Instance.Enqueue(new[] { item.Track });
            item.Refresh();
        }
    }
}
