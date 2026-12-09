using System;
using System.Windows;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;

namespace WpNavidrome
{
    public partial class SettingsPage : PhoneApplicationPage
    {
        static readonly int[] Bitrates = { 128, 192, 256, 320 };
        int bitrate;

        public SettingsPage()
        {
            InitializeComponent();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            ServerBox.Text = AppSettings.ServerUrl.Length > 0 ? AppSettings.ServerUrl : "http://";
            UserBox.Text = AppSettings.User;
            PasswordInput.Password = AppSettings.Password;
            Mp3Box.IsChecked = AppSettings.ConvertToMp3;
            WifiBox.IsChecked = AppSettings.OnlyWifi;
            CoverBox.IsChecked = AppSettings.CacheCovers;
            SystemBox.IsChecked = AppSettings.SaveToMusicLibrary;
            ShowCopyCount();
            bitrate = AppSettings.MaxBitRate;
            ShowBitrate();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            Save();
        }

        void Save()
        {
            var server = ServerBox.Text.Trim().TrimEnd('/');
            if (server == "http:" || server == "http://") server = "";
            if (server != AppSettings.ServerUrl || UserBox.Text.Trim() != AppSettings.User || PasswordInput.Password != AppSettings.Password)
                App.ReloadNeeded = true;
            AppSettings.ServerUrl = server;
            AppSettings.User = UserBox.Text;
            AppSettings.Password = PasswordInput.Password;
            AppSettings.ConvertToMp3 = Mp3Box.IsChecked == true;
            AppSettings.OnlyWifi = WifiBox.IsChecked == true;
            AppSettings.CacheCovers = CoverBox.IsChecked == true;
            AppSettings.SaveToMusicLibrary = SystemBox.IsChecked == true;
            AppSettings.MaxBitRate = bitrate;
        }

        async void Test_Click(object sender, RoutedEventArgs e)
        {
            Save();
            TestResult.Text = "connecting...";
            try
            {
                await Subsonic.PingAsync();
                TestResult.Text = "connected";
            }
            catch (Exception ex)
            {
                TestResult.Text = ex.Message;
            }
        }

        void ShowCopyCount()
        {
            int n = Library.Instance.NotInSystem().Count;
            CopyButton.IsEnabled = n > 0 && !copying;
            CopyStatus.Text = n == 0 ? "all offline songs are in the music library" : n + " offline songs are not in the music library yet";
        }

        bool copying;

        // Copies songs downloaded before the setting existed. One at a time,
        // so the page stays usable.
        async void CopyToLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (copying) return;
            copying = true;
            CopyButton.IsEnabled = false;
            var songs = Library.Instance.NotInSystem();
            int done = 0, failed = 0;
            using (var store = System.IO.IsolatedStorage.IsolatedStorageFile.GetUserStoreForApplication())
            {
                foreach (var t in songs)
                {
                    CopyStatus.Text = "copying " + (done + failed + 1) + " of " + songs.Count + "...";
                    var file = AudioPlaybackAgent.PlaylistStore.FindLocalFile(store, t.Id);
                    await CoverCache.EnsureAsync(t.CoverId);
                    if (file != null && await SystemMusic.SaveAsync(t, file))
                    {
                        Library.Instance.MarkInSystem(t.Id);
                        done++;
                    }
                    else failed++;
                    await System.Threading.Tasks.Task.Delay(50); // let the page redraw
                }
            }
            copying = false;
            ShowCopyCount();
            CopyStatus.Text = done + " songs copied" + (failed > 0 ? ", " + failed + " failed" : "");
        }

        void Bitrate_Click(object sender, RoutedEventArgs e)
        {
            int i = Array.IndexOf(Bitrates, bitrate);
            bitrate = Bitrates[(i + 1) % Bitrates.Length];
            ShowBitrate();
        }

        void ShowBitrate()
        {
            BitrateButton.Content = "MP3 bitrate: " + bitrate + " kbps";
        }
    }
}
