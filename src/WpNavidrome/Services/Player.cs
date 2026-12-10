using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using AudioPlaybackAgent;
using Microsoft.Phone.BackgroundAudio;

namespace WpNavidrome
{
    // Starts playback from the app. The queue goes to the shared file, then
    // the background player gets the first song; the agent does the rest.
    public static class Player
    {
        public static bool PlayList(IList<Track> tracks, int start, bool shuffle)
        {
            var list = tracks.ToList();
            string startId = start >= 0 && start < list.Count ? list[start].Id : null;

            if (AppSettings.OfflineMode)
                list = list.Where(t => Library.Instance.Has(t.Id)).ToList();

            // The shuffle button of a list turns shuffle mode on; with shuffle
            // mode on, a tapped song plays first and the rest is mixed.
            if (shuffle) PlaylistStore.Shuffle = true;
            List<string> order = null;
            if (PlaylistStore.Shuffle && list.Count > 0)
            {
                order = list.Select(t => t.Id).ToList();
                int first = shuffle ? -1 : list.FindIndex(t => t.Id == startId);
                var head = first >= 0 ? list[first] : null;
                var rest = list.Where((t, i) => i != first).ToList();
                PlaylistStore.Mix(rest);
                if (head != null) rest.Insert(0, head);
                list = rest;
                start = 0;
            }
            else
            {
                start = Math.Max(0, list.FindIndex(t => t.Id == startId));
            }

            if (list.Count == 0)
            {
                MessageBox.Show("None of these songs is on the phone. Turn off offline mode to stream them.", "nothing to play", MessageBoxButton.OK);
                return false;
            }

            foreach (var t in list)
                if (t.StreamUrl == null) t.StreamUrl = Subsonic.StreamUrl(t);
            PlaylistStore.Save(list, start, order);
            var audio = PlaylistStore.Current() ?? PlaylistStore.Move(1);
            if (audio == null)
            {
                MessageBox.Show("These songs cannot play on the phone. Turn on \"convert to MP3\" in the settings.", "nothing to play", MessageBoxButton.OK);
                return false;
            }
            BackgroundAudioPlayer.Instance.Track = audio;
            return true;
        }

        public static AudioTrack CurrentAudio()
        {
            try
            {
                return BackgroundAudioPlayer.Instance.Track;
            }
            catch (Exception)
            {
                // The background audio service can be gone, for example
                // right after the agent was updated.
                return null;
            }
        }

        public static PlayState State()
        {
            try
            {
                return BackgroundAudioPlayer.Instance.PlayerState;
            }
            catch (Exception)
            {
                return PlayState.Unknown;
            }
        }

        public static void TogglePlay()
        {
            if (State() == PlayState.Playing) BackgroundAudioPlayer.Instance.Pause();
            else BackgroundAudioPlayer.Instance.Play();
        }

        // The current song and the songs after it, from the shared queue.
        public static List<Track> Queue(out int index)
        {
            return PlaylistStore.Load(out index);
        }
    }
}
