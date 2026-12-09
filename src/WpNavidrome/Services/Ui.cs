using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace WpNavidrome
{
    public static class Ui
    {
        // Runs an action on the UI thread, from any thread.
        public static void Run(Action action)
        {
            var dispatcher = Deployment.Current.Dispatcher;
            if (dispatcher.CheckAccess()) action();
            else dispatcher.BeginInvoke(action);
        }

        // True if a tap started on a button inside a list row, so the row
        // itself should not react.
        public static bool IsInButton(object source)
        {
            var node = source as DependencyObject;
            while (node != null)
            {
                if (node is Button) return true;
                node = VisualTreeHelper.GetParent(node);
            }
            return false;
        }

        public static string Duration(int seconds)
        {
            if (seconds <= 0) return "";
            return (seconds / 60) + ":" + (seconds % 60).ToString("00");
        }

        public static string Duration(TimeSpan span)
        {
            return Duration((int)span.TotalSeconds);
        }

        public static void Error(string what, Exception ex)
        {
            MessageBox.Show(ex.Message, what, MessageBoxButton.OK);
        }
    }
}
