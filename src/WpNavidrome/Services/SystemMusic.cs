using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using AudioPlaybackAgent;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Media;
using Microsoft.Xna.Framework.Media.PhoneExtensions;

namespace WpNavidrome
{
    // Copies downloaded songs into the phone's own music library, so they
    // also show in Music + Videos and in other apps. The app keeps its own
    // copy: the background player can only play files from the app's
    // storage, so a library song costs its space twice.
    public static class SystemMusic
    {
        // Copies the song. Returns false if the phone refused it.
        public static Task<bool> SaveAsync(Track t, string localPath)
        {
            return OnUi(() =>
            {
                FrameworkDispatcher.Update();
                var meta = new SongMetadata
                {
                    Name = t.Title ?? "",
                    ArtistName = t.Artist ?? "",
                    AlbumArtistName = t.Artist ?? "",
                    AlbumName = string.IsNullOrEmpty(t.Album) ? (t.Source ?? "") : t.Album,
                    Duration = TimeSpan.FromSeconds(t.Duration)
                };
                var cover = PlaylistStore.CoverPath(t.CoverId);
                if (cover != null && Storage.Exists(cover)) meta.AlbumArtUri = new Uri(cover, UriKind.Relative);
                using (var library = new MediaLibrary())
                {
                    library.SaveSong(new Uri(localPath, UriKind.Relative), meta, SaveSongOperation.CopyToLibrary);
                }
                return true;
            });
        }

        // Removes the copy of a song from the music library, if it is there.
        public static void Delete(Track t)
        {
            try
            {
                FrameworkDispatcher.Update();
                using (var library = new MediaLibrary())
                {
                    var song = library.Songs.FirstOrDefault(s =>
                        s.Name == t.Title && s.Artist != null && s.Artist.Name == t.Artist);
                    if (song != null) library.Delete(song);
                }
            }
            catch (Exception)
            {
                // The user may have removed it already.
            }
        }

        // The XNA media library wants the UI thread.
        static Task<bool> OnUi(Func<bool> work)
        {
            var done = new TaskCompletionSource<bool>();
            Deployment.Current.Dispatcher.BeginInvoke(() =>
            {
                try
                {
                    done.SetResult(work());
                }
                catch (Exception)
                {
                    done.SetResult(false);
                }
            });
            return done.Task;
        }
    }
}
