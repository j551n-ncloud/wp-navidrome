using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.IsolatedStorage;
using System.Text;
using System.Windows;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Phone.Controls;

namespace WpNavidrome
{
    // Debug log with timings, for slow pages and loads. Lines go to
    // Logs/debug.log in isolated storage. On the Mac, read it with
    // "wpdeploy.py log <xap>". Writes are batched, so logging costs little.
    public static class DebugLog
    {
        public const string Path = "Logs/debug.log";
        const long MaxBytes = 256 * 1024;

        static readonly Stopwatch Clock = Stopwatch.StartNew();
        static readonly List<string> Pending = new List<string>();
        static DispatcherTimer flushTimer;

        // Milliseconds since app start.
        public static long Now { get { return Clock.ElapsedMilliseconds; } }

        public static void Write(string text)
        {
            var line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + Now.ToString().PadLeft(7) + " " + text;
            lock (Pending) Pending.Add(line);
        }

        public static void Start()
        {
            Write("---- app start");
            flushTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            flushTimer.Tick += (s, e) => Flush();
            flushTimer.Start();
        }

        public static void Flush()
        {
            string[] lines;
            lock (Pending)
            {
                if (Pending.Count == 0) return;
                lines = Pending.ToArray();
                Pending.Clear();
            }
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    Storage.EnsureDirectory(store, Path);
                    long size = 0;
                    if (store.FileExists(Path))
                        using (var f = store.OpenFile(Path, FileMode.Open, FileAccess.Read)) size = f.Length;
                    var mode = size > MaxBytes ? FileMode.Create : FileMode.Append;
                    using (var w = new StreamWriter(store.OpenFile(Path, mode, FileAccess.Write), Encoding.UTF8))
                    {
                        foreach (var l in lines) w.WriteLine(l);
                    }
                }
            }
            catch (Exception)
            {
                // A debug log must never break the app.
            }
        }

        // Logs every page change: start, navigated, first layout, idle.
        public static void WatchNavigation(PhoneApplicationFrame frame)
        {
            long start = 0;
            frame.Navigating += (s, e) =>
            {
                start = Now;
                Write("nav " + e.NavigationMode + " -> " + e.Uri);
            };
            frame.Navigated += (s, e) =>
            {
                var page = e.Content != null ? e.Content.GetType().Name : "?";
                Write("nav " + page + " navigated +" + (Now - start) + " ms");
                EventHandler layout = null;
                layout = (s2, e2) =>
                {
                    frame.LayoutUpdated -= layout;
                    Write("nav " + page + " first layout +" + (Now - start) + " ms");
                };
                frame.LayoutUpdated += layout;
                frame.Dispatcher.BeginInvoke(() => frame.Dispatcher.BeginInvoke(() =>
                    Write("nav " + page + " idle +" + (Now - start) + " ms")));
            };
        }
    }
}
