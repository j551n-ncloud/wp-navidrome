# WpNavidrome

WpNavidrome is a Navidrome client for Windows Phone 8 and 8.1. It shows your playlists, searches your library, plays music in the background and downloads songs for offline use.

<p align="center"><img src="docs/screenshot-player.png" width="300" alt="Screenshot from the Samsung ATIV S: the player streams a song as MP3 at 192 kbps, with the seek slider and the up next list"></p>

In landscape the player shows a big cover with the next songs or the synced lyrics beside it:

<p align="center">
<img src="docs/screenshot-landscape.png" width="420" alt="Landscape player on the Samsung ATIV S: cover on the left, the next six songs on the right, shuffle, playback buttons and repeat below, and the seek bar over the full width">
<img src="docs/screenshot-lyrics.png" width="420" alt="Landscape player with lyrics: the current line in the accent color, the next lines dimmed beside the cover">
</p>

## Terms

| Term | Meaning |
|---|---|
| Navidrome | The music server. The app uses its Subsonic API. |
| Subsonic API | The HTTP interface of Navidrome under `/rest/`. |
| XAP | The app package for Windows Phone 8. |
| Sideload | Install an app without the Store. |
| Developer unlock | A phone setting that permits sideloading. |
| Build PC | The Windows PC that builds the app and installs it on the phone. |

## Features

- Playlists, albums and search (artists, albums, songs).
- All albums as a cover grid and all songs as a list, both A to Z. Tap a letter to jump to another letter.
- "shuffle all" on the songs page plays 200 random songs of the library.
- Playback in the background, also with the screen locked. The lock screen and the volume overlay show the controls.
- Downloads of single songs, whole playlists or whole albums.
- Conversion to MP3 on the server for formats that the phone cannot play (FLAC, WEBM, WAV).
- Offline mode: the app shows and plays only downloaded music.
- Album covers are stored on the phone and also show offline.
- A seek slider in the player moves to any point of the song.
- Landscape player: cover left, up next or lyrics right, the seek bar over the full width.
- Lyrics: tap the cover in the player. Synced lyrics (`.lrc` files on the server) follow the song line by line. The current line is large and in the accent color. Tap a line to go to it.
- Downloaded songs keep their lyrics on the phone, so the lyrics also show offline.
- Downloads can also go into the phone music library (Music + Videos and other apps). This setting uses the storage space twice, because the app also keeps its own copy.
- Delete downloaded songs with the delete button, or hold an album on the offline page to delete all its songs.
- The password is stored encrypted on the phone.
- Albums and songs show the list of the last visit at once and check the server every 6 hours (or with the refresh button).
- Settings show the cache size and can clear it. Covers of downloaded songs stay.

## Requirements

- A phone with Windows Phone 8.0 or 8.1.
- A Windows PC (Windows 8 or newer, 64 bit) as build PC. With the Mac build, you need it only once, to copy the reference assemblies and to unlock the phone.
- A USB cable for the phone.
- A Navidrome server that the phone can reach.

## Set up the build PC

1. Install Visual Studio 2015 Community. Newer versions cannot build Windows Phone 8 apps. You get it from my.visualstudio.com under older downloads.
2. In the installer, select "Windows Phone 8.0 SDK" under "Windows and Web Development".
3. Do not install the emulator. It needs Hyper-V, and the app installs directly on the phone.
4. If you want to build from the Mac, turn on the OpenSSH server: open Settings > Apps > Optional features and add "OpenSSH Server".

## Unlock the phone

1. Connect the phone to the build PC with the USB cable.
2. Unlock the phone screen.
3. On the build PC, start "Windows Phone Developer Registration". The tool comes with the SDK.
4. Sign in with your Microsoft account and click "Register".
5. If the registration fails, the Microsoft server is offline. It has been dead since about 2017, so this step no longer works for new phones. Use the method below instead.

### Samsung ATIV S (GT-I8750), server offline

The Microsoft unlock server is gone, so flash a pre-interop-unlocked ROM instead. The device is not bricked by a failed flash of the CSC only.

1. Get `-WOLF-`'s `wolfROM_unlocked_clean_DOC2` ROM (`.wp8`) and its `FullFS.csc`. The unlock lives in the CSC.
2. Flash both with the WP8 SMD binary downloader: the `.wp8` in the orange slot, `FullFS.csc` in the green slot, DL option ALL.
3. In GDR2 download mode the phone enumerates as USB `VID_045E&PID_062B` ("USB DOWNLOADER"), not `VID_04E8&PID_685D`. Bind WinUSB to it (Zadig) before the flasher sees it.
4. The ROM is interop-unlocked on first boot. Sideloading then works without a developer account.

## Build and install

### On the build PC

1. Copy this folder to the build PC.
2. Connect the phone and unlock its screen.
3. Open a command prompt in the folder.
4. Run `build.cmd`. The script builds the app and installs it on the phone.

For a release build, run `build.cmd Release`. To build without installing, run `build.cmd Debug nodeploy`.

`build.cmd` updates the app that is on the phone, so the settings and the downloaded songs stay. For the first installation, run `build.cmd Debug install`.

CAUTION: `install` on a phone that already has the app deletes all app data: settings, downloads and lyrics. Use it only for the first installation.

### From the Mac, without Windows

The Mac builds the XAP itself and installs it over USB. The build PC is only necessary once, to copy the reference assemblies.

Terms for this section:

| Term | Meaning |
|---|---|
| Reference assemblies | The Windows Phone 8.1 DLLs that the compiler needs. They come with the Windows Phone SDK. |
| wpdeploy | A separate tool that installs XAPs over USB without Windows: https://github.com/j551n-ncloud/wpdeploy |

Do these steps one time:

1. Install .NET: `brew install dotnet`. The build uses its C# compiler.
2. Install libusb: `brew install libusb`.
3. Clone wpdeploy next to this repository, so that the folder is `../wpdeploy`. Set it up as its README tells you.
4. Copy all DLLs from `C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\WindowsPhone\v8.1` on the build PC to `tools/macbuild/sdk/`.
5. Copy `C:\Program Files (x86)\Windows Phone Silverlight Kits\8.1\Windows Metadata\Windows.winmd` to `tools/macbuild/sdk/`.

Do not commit `tools/macbuild/sdk/`. The files belong to the Microsoft SDK. Git ignores the folder.

To build and install:

1. Connect the phone to the Mac and unlock its screen.
2. Run `./deploy.sh mac`.

The script builds the app with `tools/macbuild/build.py` and updates the app on the phone. The settings and the downloaded songs stay. For a release build, run `./deploy.sh mac Release`. To build only, run `./deploy.sh mac Debug nodeploy`.

The Mac build does not check the XAML files. A XAML error shows as a crash when the page opens on the phone.

#### Precompile (recommended)

Without precompiled code, the phone compiles each method at first use, on every app start. All pages then load slowly. AppDeployCmd on a Windows PC does this step on its own. `deploy.sh mac` does it too, with Wine on this Mac:

```sh
./deploy.sh mac Release
```

`tools/macbuild/precompile.py` runs `MDILXAPCompile.exe` under Wine and puts the precompiled DLLs in the XAP. The result is byte for byte the same as on a Windows PC.

Do this one time:

```sh
tools/macbuild/setup-mdil.sh windows-pc
```

That installs Wine with wine-mono under `~/Applications` and `~/.wine-mdil`, and copies `MdilXapCompilev8.0` from the Windows Phone 8.1 SDK on that PC to `tools/macbuild/mdil/`. Without the PC argument, copy the folder there by hand. Git ignores it, the files are not redistributable.

To precompile on a Windows PC instead, set `WP_MDIL_HOST`:

```sh
WP_MDIL_HOST=user@windows-pc ./deploy.sh mac Release
```

Without either, the app still installs, just with slow pages.

### From the Mac, with the build PC

1. Make sure that you can connect to the build PC with `ssh`.
2. Connect the phone to the build PC and unlock its screen.
3. Run this command:

```sh
WP_BUILD_HOST=user@windows-pc ./deploy.sh
```

The script copies the project to `C:\build\wp-navidrome`, builds it and installs it. To use a different folder, set `WP_BUILD_DIR`.

## First start

1. Open the app. The settings page opens.
2. Enter the server address, for example `http://192.168.0.10:4533`.
3. Enter your user name and password.
4. Tap "test connection". The app shows "connected" if the settings are correct.
5. Tap the back button. The app loads your playlists.

## Limits

- HTTPS: Windows Phone 8 does not trust many current certificates, for example Let's Encrypt. Use plain HTTP in your home network.
- Downloads run only while the app is open. They continue when the screen locks, but they stop when you close the app.
- The phone plays MP3, AAC (M4A) and WMA. Other formats need "convert to MP3" in the settings. This setting also needs transcoding (ffmpeg) on the Navidrome server.

## Project structure

| Path | Content |
|---|---|
| `src/WpNavidrome/` | The app: pages, Subsonic client, downloads, cover cache. |
| `src/AudioPlaybackAgent/` | The background audio agent. It plays the queue when the app is closed. |
| `tools/make_icons.py` | Draws the icons. Run `python3 tools/make_icons.py` after a change. |
| `tools/make-deployable.ps1` | Turns the MSBuild XAP into a side-loadable one. The raw XAP does not install. |
| `build.cmd` | Builds, makes the deployable XAP, and installs on the build PC. |
| `deploy.sh` | `./deploy.sh mac` builds and installs on the Mac. Without `mac`, it copies the project to the build PC and runs `build.cmd`. |
| `tools/macbuild/build.py` | Builds the side-loadable XAP on macOS or Linux, without MSBuild. |
| `tools/macbuild/precompile.py` | Precompiles a XAP to MDIL, with Wine on the Mac or on a Windows PC over SSH. |
| `tools/macbuild/setup-mdil.sh` | One-time setup for the local precompile: Wine, wine-mono, the MDIL tools. |
