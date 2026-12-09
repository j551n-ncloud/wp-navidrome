using System;
using Microsoft.Phone.BackgroundAudio;

namespace AudioPlaybackAgent
{
    // Runs in its own process and keeps the music going when the app is
    // closed or the screen is locked. The phone calls it for every button
    // press (app, lock screen, volume overlay) and every player state change.
    public class AudioPlayer : AudioPlayerAgent
    {
        protected override void OnPlayStateChanged(BackgroundAudioPlayer player, AudioTrack track, PlayState playState)
        {
            switch (playState)
            {
                case PlayState.TrackReady:
                    // The player starts at 0.85, about 1.4 dB below the system level.
                    // Play at full app volume; the phone volume keys still rule.
                    player.Volume = 1.0;
                    player.Play();
                    break;
                case PlayState.TrackEnded:
                    // Repeat one plays the song again; skipping still moves on.
                    var next = PlaylistStore.Repeat == RepeatMode.One ? PlaylistStore.Current() : PlaylistStore.Move(1);
                    if (next != null) player.Track = next;
                    break;
            }
            NotifyComplete();
        }

        protected override void OnUserAction(BackgroundAudioPlayer player, AudioTrack track, UserAction action, object param)
        {
            switch (action)
            {
                case UserAction.Play:
                    if (player.Track == null)
                    {
                        var current = PlaylistStore.Current();
                        if (current != null) player.Track = current;
                    }
                    else if (player.PlayerState != PlayState.Playing)
                    {
                        player.Play();
                    }
                    break;
                case UserAction.Pause:
                    if (player.PlayerState == PlayState.Playing) player.Pause();
                    break;
                case UserAction.Stop:
                    player.Stop();
                    break;
                case UserAction.SkipNext:
                    var next = PlaylistStore.Move(1);
                    if (next != null) player.Track = next;
                    break;
                case UserAction.SkipPrevious:
                    // Like most players: restart the song unless it just began.
                    if (player.Position.TotalSeconds > 4) player.Position = TimeSpan.Zero;
                    else
                    {
                        var prev = PlaylistStore.Move(-1);
                        if (prev != null) player.Track = prev;
                    }
                    break;
                case UserAction.FastForward:
                    player.FastForward();
                    break;
                case UserAction.Rewind:
                    player.Rewind();
                    break;
                case UserAction.Seek:
                    player.Position = (TimeSpan)param;
                    break;
            }
            NotifyComplete();
        }

        protected override void OnError(BackgroundAudioPlayer player, AudioTrack track, Exception error, bool isFatal)
        {
            if (isFatal)
            {
                Abort();
                return;
            }
            // A song that cannot play (server gone, broken file): try the next one.
            var next = PlaylistStore.Move(1);
            if (next != null) player.Track = next;
            NotifyComplete();
        }

        protected override void OnCancel()
        {
        }
    }
}
