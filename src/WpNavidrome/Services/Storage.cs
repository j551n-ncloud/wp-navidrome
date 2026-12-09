using System;
using System.IO;
using System.IO.IsolatedStorage;
using System.Text;

namespace WpNavidrome
{
    // Small helpers around isolated storage, the app's private file area.
    public static class Storage
    {
        public static void EnsureDirectory(IsolatedStorageFile store, string filePath)
        {
            int slash = filePath.LastIndexOf('/');
            if (slash <= 0) return;
            var dir = filePath.Substring(0, slash);
            if (!store.DirectoryExists(dir)) store.CreateDirectory(dir);
        }

        public static void WriteText(string path, string text)
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    EnsureDirectory(store, path);
                    using (var w = new StreamWriter(store.CreateFile(path), Encoding.UTF8))
                    {
                        w.Write(text);
                    }
                }
            }
            catch (Exception)
            {
                // A cache file that cannot be written is not worth a crash.
            }
        }

        public static string ReadText(string path)
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (!store.FileExists(path)) return null;
                    using (var r = new StreamReader(store.OpenFile(path, FileMode.Open, FileAccess.Read)))
                    {
                        return r.ReadToEnd();
                    }
                }
            }
            catch (Exception)
            {
                return null;
            }
        }

        public static bool Exists(string path)
        {
            using (var store = IsolatedStorageFile.GetUserStoreForApplication())
            {
                return store.FileExists(path);
            }
        }

        public static void Delete(string path)
        {
            try
            {
                using (var store = IsolatedStorageFile.GetUserStoreForApplication())
                {
                    if (store.FileExists(path)) store.DeleteFile(path);
                }
            }
            catch (Exception)
            {
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes >= 1024L * 1024 * 1024) return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
            return (bytes / (1024 * 1024)) + " MB";
        }
    }
}
