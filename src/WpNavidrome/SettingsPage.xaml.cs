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
