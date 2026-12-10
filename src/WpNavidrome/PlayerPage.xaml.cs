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
            if (!App.Obscured) timer.Start();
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

            ArtistText.Text = (audio.Artist ?? "").ToLower();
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
            UpNextList.ItemsSource = next.Take(3).Select(t =>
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
        async void Cover_Tap(object sender, System.Windows.Input.GestureEventArgs e)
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
