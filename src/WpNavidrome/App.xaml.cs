using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Navigation;
using Microsoft.Phone.Controls;
using Microsoft.Phone.Shell;

namespace WpNavidrome
{
    public partial class App : Application
    {
        public static PhoneApplicationFrame RootFrame { get; private set; }

        // Set by the settings page when the server or login changed, so the
        // main page loads the playlists again.
        public static bool ReloadNeeded { get; set; }

        bool phoneApplicationInitialized;

        public App()
        {
            DebugLog.Start();
            UnhandledException += Application_UnhandledException;
            InitializeComponent();
            InitializePhoneApplication();
        }

        void Application_Launching(object sender, LaunchingEventArgs e) { DebugLog.Write("app launching"); }
        void Application_Activated(object sender, ActivatedEventArgs e) { DebugLog.Write("app activated, preserved=" + e.IsApplicationInstancePreserved); }
        void Application_Deactivated(object sender, DeactivatedEventArgs e) { DebugLog.Write("app deactivated"); DebugLog.Flush(); }
        void Application_Closing(object sender, ClosingEventArgs e) { DebugLog.Write("app closing"); DebugLog.Flush(); }

        void RootFrame_NavigationFailed(object sender, NavigationFailedEventArgs e)
        {
            if (Debugger.IsAttached) Debugger.Break();
        }

        void Application_UnhandledException(object sender, ApplicationUnhandledExceptionEventArgs e)
        {
            if (Debugger.IsAttached)
            {
                Debugger.Break();
                return;
            }
            // Show the error instead of closing the app without a word.
            DebugLog.Write("unhandled exception: " + e.ExceptionObject);
            DebugLog.Flush();
            e.Handled = true;
            Deployment.Current.Dispatcher.BeginInvoke(() =>
                MessageBox.Show(e.ExceptionObject.Message, "something went wrong", MessageBoxButton.OK));
        }

        void InitializePhoneApplication()
        {
            if (phoneApplicationInitialized) return;
            RootFrame = new PhoneApplicationFrame();
            RootFrame.Navigated += CompleteInitializePhoneApplication;
            RootFrame.NavigationFailed += RootFrame_NavigationFailed;
            DebugLog.WatchNavigation(RootFrame);
            // After the first download the app also runs under the lock screen
            // (idle detection stays off until restart). Pages stop their timers
            // while the frame is obscured, so the locked app uses no CPU.
            RootFrame.Obscured += (s, e) => SetObscured(true);
            RootFrame.Unobscured += (s, e) => SetObscured(false);
            phoneApplicationInitialized = true;
        }

        public static bool Obscured { get; private set; }
        public static event EventHandler ObscuredChanged;

        static void SetObscured(bool obscured)
        {
            Obscured = obscured;
            var handler = ObscuredChanged;
            if (handler != null) handler(null, EventArgs.Empty);
        }

        void CompleteInitializePhoneApplication(object sender, NavigationEventArgs e)
        {
            if (RootVisual != RootFrame) RootVisual = RootFrame;
            RootFrame.Navigated -= CompleteInitializePhoneApplication;
        }
    }
}
