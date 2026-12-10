using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using AudioPlaybackAgent;
using Microsoft.Phone.BackgroundAudio;
using Microsoft.Phone.Controls;

namespace WpNavidrome
{
    public class UpNextEntry
    {
        public string Title { get; set; }
        public string State { get; set; }
        public Brush StateBrush { get; set; }
    }

    public partial class PlayerPage : PhoneApplicationPage
    {
        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        // Dragging the slider fires many changes; seek once it rests for a moment.
        readonly DispatcherTimer seekTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        // Synced lyrics move on every quarter second, only while they are shown.
        readonly DispatcherTimer lyricsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        // The sung line is big and in the accent color; the others step back.
        static readonly Brush UpcomingBrush = new SolidColorBrush(Color.FromArgb(0x99, 0xFF, 0xFF, 0xFF));
        static readonly Brush PastBrush = new SolidColorBrush(Color.FromArgb(0x55, 0xFF, 0xFF, 0xFF));
        const double LineSize = 24, CurrentLineSize = 30;
        string shownTrackId;
        string lyricsTrackId;
        List<LyricLine> lyricLines;
        List<TextBlock> lyricBlocks;
        int activeLine = -2;
        bool updatingSlider;
        bool seekPending;
        double pendingFraction;

        public PlayerPage()
        {
            InitializeComponent();
            PlayerGrid.SizeChanged += (s, e) => FitCover();
            timer.Tick += (s, e) => UpdatePosition();
            seekTimer.Tick += (s, e) => Seek();
            lyricsTimer.Tick += (s, e) => UpdateLyrics();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            BackgroundAudioPlayer.Instance.PlayStateChanged += OnPlayStateChanged;
            App.ObscuredChanged += OnObscuredChanged;
            shownTrackId = null;
            UpdateModeButtons();
            UpdateTrack();
            ApplyLayout(Orientation);
            if (!App.Obscured) timer.Start();
        }

        protected override void OnOrientationChanged(OrientationChangedEventArgs e)
        {
            base.OnOrientationChanged(e);
            ApplyLayout(e.Orientation);
        }

        bool landscape;
        // Landscape: the right column shows up next, or the lyrics after a tap on the cover.
        bool lyricsWanted;

        // Portrait: header, cover (with shuffle, repeat and the source beside it), track
        // info, seek bar, buttons and up next from top to bottom; lyrics open over the page
        // with a tap on the cover.
        // Landscape: a big cover left and up next or lyrics right; below them the track
        // info with the source on the left and shuffle, buttons and repeat on the right;
        // the seek bar over the full width at the bottom.
        void ApplyLayout(PageOrientation orientation)
        {
            landscape = (orientation & PageOrientation.Landscape) != 0;
            var auto = GridLength.Auto;
            var star = new GridLength(1, GridUnitType.Star);
            PlayerGrid.RowDefinitions[0].Height = landscape ? star : auto;
            PlayerGrid.RowDefinitions[5].Height = landscape ? auto : star;
            PlayerGrid.Margin = landscape ? new Thickness(12, 8, 12, 0) : new Thickness(24, 20, 24, 0);

            if (landscape)
            {
                Place(CoverPanel, 0, 0, 1, 1);
                Place(LyricsPanel, 0, 1, 1, 1);
                Place(UpNextPanel, 0, 1, 1, 1);
                Place(TrackInfo, 3, 0, 1, 1);
                Place(ControlsRow, 3, 1, 1, 1);
                Place(SeekRow, 4, 0, 1, 2);
                // Shuffle and repeat go around the playback buttons, the source under the title.
                MoveTo(ShuffleButton, ControlsRow, 0);
                MoveTo(RepeatButton, ControlsRow, ControlsRow.Children.Count);
                MoveTo(SourcePanel, TrackInfo, TrackInfo.Children.Count);
            }
            else
            {
                MoveTo(ShuffleButton, SideIcons, 0);
                MoveTo(RepeatButton, SideIcons, 1);
                MoveTo(SourcePanel, CoverPanel, CoverPanel.Children.Count);
                Place(CoverPanel, 1, 0, 1, 2);
                Place(LyricsPanel, 0, 0, 6, 2);
                Place(TrackInfo, 2, 0, 1, 2);
                Place(SeekRow, 3, 0, 1, 2);
                Place(ControlsRow, 4, 0, 1, 2);
                Place(UpNextPanel, 5, 0, 1, 2);
            }
            HeaderPanel.Visibility = landscape ? Visibility.Collapsed : Visibility.Visible;
            ArtistLine.Visibility = landscape ? Visibility.Visible : Visibility.Collapsed;
            SideIcons.Visibility = landscape ? Visibility.Collapsed : Visibility.Visible;
            CoverPanel.Margin = new Thickness(0, landscape ? 0 : 12, 0, 0);
            CoverPanel.ColumnDefinitions[1].Width = landscape ? new GridLength(0) : star;
            SetCoverSize(300);
            CoverPanel.VerticalAlignment = landscape ? VerticalAlignment.Center : VerticalAlignment.Top;

            TrackInfo.VerticalAlignment = landscape ? VerticalAlignment.Center : VerticalAlignment.Top;
            TitleText.Margin = new Thickness(0, landscape ? 0 : 16, 0, 0);
            TitleText.FontSize = landscape ? 24 : 28;
            SourcePanel.Margin = landscape ? new Thickness(0, 2, 0, 0) : new Thickness(16, 0, 0, 0);
            SourcePanel.Orientation = landscape ? System.Windows.Controls.Orientation.Horizontal : System.Windows.Controls.Orientation.Vertical;
            SourceText.Margin = new Thickness(0, 0, landscape ? 8 : 0, 0);
            ShuffleButton.Margin = new Thickness(0, 0, landscape ? 12 : 0, 0);
            RepeatButton.Margin = landscape ? new Thickness(12, 0, 0, 0) : new Thickness(0, 8, 0, 0);
            ShuffleButton.VerticalAlignment = RepeatButton.VerticalAlignment = VerticalAlignment.Center;
            ControlsRow.Margin = new Thickness(0, landscape ? 2 : 12, 0, 0);
            ControlsRow.HorizontalAlignment = HorizontalAlignment.Center;
            // The play button sits between previous and next; less room around it in landscape.
            PlayPauseButton.Margin = new Thickness(landscape ? 20 : 32, 0, landscape ? 20 : 32, 0);
            SeekRow.Margin = new Thickness(0, landscape ? 0 : 4, 0, -6);

            UpNextPanel.Margin = new Thickness(landscape ? 20 : 0, landscape ? -18 : 0, 0, 0);
            UpNextPanel.Visibility = Visibility.Visible;

            // Lyrics: an overlay in portrait, the right column in landscape.
            LyricsPanel.Margin = landscape ? new Thickness(20, 0, 0, 0) : new Thickness(-24, -20, -24, 0);
            LyricsPanel.Background = landscape ? new SolidColorBrush(Colors.Black) : new SolidColorBrush(Color.FromArgb(0xE6, 0, 0, 0));
            LyricsHint.Visibility = landscape ? Visibility.Collapsed : Visibility.Visible;
            LyricsTitle.Visibility = landscape ? Visibility.Collapsed : Visibility.Visible;
            LyricsHeader.Margin = landscape ? new Thickness(0) : new Thickness(24, 20, 24, 8);
            LyricsScroll.Margin = landscape ? new Thickness(0) : new Thickness(24, 0, 24, 0);
            ShowLyricsStatus();
            shownTrackId = null; // refill up next: landscape shows more songs
            UpdateTrack();
            if (landscape && lyricsWanted)
            {
                OpenLyrics();
            }
            else
            {
                CloseLyrics();
            }
            Dispatcher.BeginInvoke(FitCover);
        }

        // Portrait: a fixed 300 px cover. Landscape: the left column is exactly as wide as
        // the cover, so long titles end with "..." instead of pushing the buttons out, and
        // the cover fills the height that is left above the track info.
        void SetCoverSize(double size)
        {
            CoverImage.Width = CoverImage.Height = CoverBack.Width = CoverBack.Height = size;
            CoverPanel.ColumnDefinitions[0].Width = new GridLength(size);
            PlayerGrid.ColumnDefinitions[0].Width = landscape ? new GridLength(size) : GridLength.Auto;
        }

        void FitCover()
        {
            if (!landscape) return;
            double room = PlayerGrid.RowDefinitions[0].ActualHeight - 8;
            if (room <= 0) return;
            double size = Math.Max(200, Math.Min(330, Math.Floor(room)));
            if (Math.Abs(size - CoverImage.Width) >= 2) SetCoverSize(size);
        }

        // In landscape the lyrics status shows only when there are no lyrics to show.
        void ShowLyricsStatus()
        {
            bool hide = landscape && lyricBlocks != null && lyricBlocks.Count > 0;
            LyricsStatus.Visibility = hide ? Visibility.Collapsed : Visibility.Visible;
        }

        static void MoveTo(FrameworkElement element, Panel target, int index)
        {
            var parent = element.Parent as Panel;
            if (parent == target) return;
            if (parent != null) parent.Children.Remove(element);
            target.Children.Insert(Math.Min(index, target.Children.Count), element);
        }

        void CloseLyrics()
        {
            LyricsPanel.Visibility = Visibility.Collapsed;
            lyricsTimer.Stop();
        }

        static void Place(FrameworkElement e, int row, int column, int rowSpan, int columnSpan)
        {
            Grid.SetRow(e, row);
            Grid.SetColumn(e, column);
            Grid.SetRowSpan(e, rowSpan);
            Grid.SetColumnSpan(e, columnSpan);
        }

        // Lock screen, call or toast over the page: stop the position and lyrics
        // timers; start them again when the page shows.
        void OnObscuredChanged(object sender, EventArgs e)
        {
            if (App.Obscured)
            {
                timer.Stop();
                lyricsTimer.Stop();
                return;
            }
            UpdatePosition();
            timer.Start();
            if (LyricsPanel.Visibility == Visibility.Visible && IsSynced())
            {
                activeLine = -2;
                lyricsTimer.Start();
                UpdateLyrics();
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            BackgroundAudioPlayer.Instance.PlayStateChanged -= OnPlayStateChanged;
            App.ObscuredChanged -= OnObscuredChanged;
            timer.Stop();
            seekTimer.Stop();
            lyricsTimer.Stop();
            seekPending = false;
        }

        void OnPlayStateChanged(object sender, EventArgs e)
        {
            Ui.Run(UpdateTrack);
        }

        void UpdateTrack()
        {
            var audio = Player.CurrentAudio();
            var icon = Player.State() == PlayState.Playing ? "pause" : "play";
            PlayPauseIcon.Source = new BitmapImage(new Uri("/Assets/Icons/" + icon + ".png", UriKind.Relative));
            UpdatePosition();
            if (audio == null)
            {
                TitleText.Text = "nothing playing";
                return;
            }
            if (audio.Tag == shownTrackId) return;
            shownTrackId = audio.Tag;
            lyricsTrackId = null;
            LyricsPanel.Visibility = Visibility.Collapsed;
            lyricsTimer.Stop();
            if (landscape && lyricsWanted) OpenLyrics(); // open lyrics follow the song

            ArtistText.Text = (audio.Artist ?? "").ToLower();
            ArtistLine.Text = audio.Artist ?? "";
            TitleText.Text = audio.Title ?? "";
            bool local = audio.Source != null && !audio.Source.IsAbsoluteUri;
            SourceText.Text = local ? "offline" : "streaming";

            int index;
            var queue = Player.Queue(out index);
            var current = queue.FirstOrDefault(t => t.Id == audio.Tag);
            CoverImage.Source = null;
            if (current != null)
            {
                bool raw = Subsonic.IsPlayable(current.Suffix) && AppSettings.MaxBitRate >= 320;
                FormatText.Text = local || raw ? current.Suffix.ToUpper() : "MP3 · " + AppSettings.MaxBitRate + " kbps";
                LoadCover(current.CoverId);
            }
            else
            {
                FormatText.Text = "";
            }
            ShowQueue(audio, queue);
        }

        // "song 3 of 20" and the next three songs.
        void ShowQueue(AudioTrack audio, List<Track> queue)
        {
            var current = queue.FirstOrDefault(t => t.Id == audio.Tag);
            if (current == null)
            {
                AlbumText.Text = audio.Album ?? "";
                UpNextList.ItemsSource = null;
                return;
            }
            int position = queue.IndexOf(current);
            AlbumText.Text = current.Album + " · song " + (position + 1) + " of " + queue.Count;
            var accent = (Brush)Application.Current.Resources["PhoneAccentBrush"];
            var dim = (Brush)Application.Current.Resources["DimBrush"];
            var next = queue.Skip(position + 1).ToList();
            if (PlaylistStore.Repeat == RepeatMode.All) next.AddRange(queue.Take(position)); // wraps around
            UpNextList.ItemsSource = next.Take(landscape ? 6 : 3).Select(t =>
            {
                bool offline = Library.Instance.Has(t.Id);
                return new UpNextEntry { Title = t.Title, State = offline ? "offline" : "stream", StateBrush = offline ? accent : dim };
            }).ToList();
        }

        void UpdateModeButtons()
        {
            var repeat = PlaylistStore.Repeat;
            ShuffleIcon.Opacity = PlaylistStore.Shuffle ? 1.0 : 0.35;
            RepeatIcon.Opacity = repeat == RepeatMode.Off ? 0.35 : 1.0;
            RepeatIcon.Source = new BitmapImage(new Uri(
                "/Assets/Icons/" + (repeat == RepeatMode.One ? "repeatone" : "repeat") + ".png", UriKind.Relative));
        }

        void Shuffle_Click(object sender, RoutedEventArgs e)
        {
            PlaylistStore.SetShuffle(!PlaylistStore.Shuffle);
            UpdateModeButtons();
            RefreshQueue();
        }

        // Off, then all, then one, then off again.
        void Repeat_Click(object sender, RoutedEventArgs e)
        {
            PlaylistStore.Repeat = (RepeatMode)(((int)PlaylistStore.Repeat + 1) % 3);
            UpdateModeButtons();
            RefreshQueue();
        }

        void RefreshQueue()
        {
            var audio = Player.CurrentAudio();
            if (audio == null) return;
            int index;
            ShowQueue(audio, Player.Queue(out index));
        }

        async void LoadCover(string coverId)
        {
            try
            {
                CoverImage.Source = await CoverCache.LoadAsync(coverId, 450, true);
            }
            catch (Exception)
            {
            }
        }

        void UpdatePosition()
        {
            TimeSpan position = TimeSpan.Zero, duration = TimeSpan.Zero;
            try
            {
                var player = BackgroundAudioPlayer.Instance;
                if (player.Track != null)
                {
                    position = player.Position;
                    duration = player.Track.Duration;
                }
            }
            catch (Exception)
            {
            }
            DurationText.Text = Ui.Duration(duration);
            if (seekPending) return; // the user is moving the slider
            PositionText.Text = Ui.Duration(position);
            updatingSlider = true;
            PositionSlider.Value = duration.TotalSeconds > 0 ? Math.Min(1, position.TotalSeconds / duration.TotalSeconds) : 0;
            updatingSlider = false;
        }

        static TimeSpan TrackDuration()
        {
            try
            {
                var track = BackgroundAudioPlayer.Instance.Track;
                return track != null ? track.Duration : TimeSpan.Zero;
            }
            catch (Exception)
            {
                return TimeSpan.Zero;
            }
        }

        void PositionSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (updatingSlider) return;
            pendingFraction = e.NewValue;
            seekPending = true;
            PositionText.Text = Ui.Duration(TimeSpan.FromSeconds(TrackDuration().TotalSeconds * pendingFraction));
            seekTimer.Stop();
            seekTimer.Start();
        }

        void Seek()
        {
            seekTimer.Stop();
            try
            {
                var duration = TrackDuration();
                if (duration.TotalSeconds > 0)
                    BackgroundAudioPlayer.Instance.Position = TimeSpan.FromSeconds(duration.TotalSeconds * pendingFraction);
            }
            catch (Exception)
            {
                // Some streams cannot seek; the slider snaps back on the next tick.
            }
            seekPending = false;
        }

        // Tap the cover to show the lyrics of the current song. Synced lyrics
        // follow the song line by line; tapping a line jumps there.
        void Cover_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            if (landscape && LyricsPanel.Visibility == Visibility.Visible)
            {
                lyricsWanted = false;
                CloseLyrics();
                return;
            }
            lyricsWanted = true;
            OpenLyrics();
        }

        async void OpenLyrics()
        {
            var audio = Player.CurrentAudio();
            if (audio == null) return;
            LyricsPanel.Visibility = Visibility.Visible;
            if (lyricsTrackId == audio.Tag)
            {
                activeLine = -2; // scroll to the current line again
                if (IsSynced()) lyricsTimer.Start();
                UpdateLyrics();
                return;
            }
            lyricsTrackId = audio.Tag;
            LyricsTitle.Text = audio.Title ?? "";
            LyricsStatus.Text = "loading lyrics...";
            LyricsLines.Children.Clear();
            lyricLines = null;
            LyricsResult result;
            try
            {
                result = await Subsonic.GetLyricsForAsync(audio.Tag, audio.Artist, audio.Title);
            }
            catch (Exception)
            {
                result = null;
            }
            if (lyricsTrackId != audio.Tag) return; // the song changed meanwhile
            if (result == null) lyricsTrackId = null; // try again on the next tap
            ShowLyrics(result);
        }

        void ShowLyrics(LyricsResult result)
        {
            LyricsLines.Children.Clear();
            lyricBlocks = new List<TextBlock>();
            var lines = result != null ? result.Lines : null;
            lyricLines = lines;
            activeLine = -2;
            if (lines == null || lines.Count == 0)
            {
                LyricsStatus.Text = "no lyrics found for this song";
                ShowLyricsStatus();
                return;
            }
            bool synced = IsSynced();
            var from = result.Source == "phone" ? "saved on the phone" : "from the server";
            LyricsStatus.Text = synced
                ? "synced, " + from + " · tap a line to jump there"
                : "plain lyrics " + from + ": no timing for this song, so they do not follow it";
            for (int i = 0; i < lines.Count; i++)
            {
                var line = lines[i];
                var block = new TextBlock
                {
                    Text = line.Text.Length > 0 ? line.Text : " ",
                    FontSize = LineSize,
                    FontFamily = (FontFamily)Application.Current.Resources["PhoneFontFamilySemiLight"],
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 6, 0, 6),
                    Foreground = synced ? UpcomingBrush : new SolidColorBrush(Colors.White)
                };
                if (synced && line.StartMs >= 0)
                {
                    int startMs = line.StartMs;
                    block.Tap += (s, args) =>
                    {
                        args.Handled = true; // do not close the panel
                        SeekToMs(startMs);
                    };
                }
                lyricBlocks.Add(block);
                LyricsLines.Children.Add(block);
            }
            LyricsScroll.ScrollToVerticalOffset(0);
            ShowLyricsStatus();
            if (synced)
            {
                LyricsContent.UpdateLayout(); // positions are needed to scroll to a line
                lyricsTimer.Start();
                UpdateLyrics();
            }
        }

        bool IsSynced()
        {
            return lyricLines != null && lyricLines.Any(l => l.StartMs >= 0);
        }

        void UpdateLyrics()
        {
            if (!IsSynced() || lyricBlocks == null || LyricsPanel.Visibility != Visibility.Visible) return;
            double ms;
            try
            {
                ms = BackgroundAudioPlayer.Instance.Position.TotalMilliseconds;
            }
            catch (Exception)
            {
                return;
            }
            int current = -1;
            for (int i = 0; i < lyricLines.Count; i++)
                if (lyricLines[i].StartMs >= 0 && lyricLines[i].StartMs <= ms) current = i;
            if (current == activeLine) return;
            activeLine = current;

            var accent = (Brush)Application.Current.Resources["PhoneAccentBrush"];
            for (int i = 0; i < lyricBlocks.Count; i++)
            {
                lyricBlocks[i].Foreground = i == current ? accent : i < current ? PastBrush : UpcomingBrush;
                lyricBlocks[i].FontSize = i == current ? CurrentLineSize : LineSize;
            }

            if (current >= 0)
            {
                try
                {
                    LyricsContent.UpdateLayout(); // the bigger line moved the ones below
                    // Keep the sung line in the upper third, where the eye reads.
                    var y = lyricBlocks[current].TransformToVisual(LyricsContent).Transform(new Point(0, 0)).Y;
                    LyricsScroll.ScrollToVerticalOffset(Math.Max(0, y - LyricsScroll.ViewportHeight / 3));
                }
                catch (Exception)
                {
                }
            }
        }

        void SeekToMs(int ms)
        {
            try
            {
                BackgroundAudioPlayer.Instance.Position = TimeSpan.FromMilliseconds(ms);
            }
            catch (Exception)
            {
                // Some streams cannot seek.
            }
            activeLine = -2;
            UpdatePosition();
        }

        void LyricsPanel_Tap(object sender, System.Windows.Input.GestureEventArgs e)
        {
            lyricsWanted = false;
            LyricsPanel.Visibility = Visibility.Collapsed;
            lyricsTimer.Stop();
        }

        void PlayPause_Click(object sender, RoutedEventArgs e)
        {
            Player.TogglePlay();
        }

        void Previous_Click(object sender, RoutedEventArgs e)
        {
            BackgroundAudioPlayer.Instance.SkipPrevious();
        }

        void Next_Click(object sender, RoutedEventArgs e)
        {
            BackgroundAudioPlayer.Instance.SkipNext();
        }
    }
}
