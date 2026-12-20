# SpotMobile 1703

A Windows Phone 10 Mobile (1703 / build 15063+) Metro-style Spotify client built with UWP (C# / XAML).

## Features
- **Windows Phone Metro UI**: 6-tab `Pivot` (`now playing`, `home`, `playlists`, `search`, `liked`, `settings`) with Zune-style album backdrop, live 4-bar equalizer, pulsing album glow, and staggered list transitions.
- **Dual Playback Modes**:
  - **Local 30s Preview**: Plays Spotify preview clips directly on the phone with `MediaPlayer`, progress bar, auto-advance queue, and lock screen `SystemMediaTransportControls`.
  - **Spotify Connect**: Pick any active Spotify Connect device, play/pause/skip, and sync current playback.
- **Cloud Build**: Includes a GitHub Actions workflow that builds a signed **ARM** `.appxbundle` without needing Visual Studio locally.

## How to Build & Install
1. Push this folder to a GitHub repository.
2. Open the **Actions** tab on GitHub and download the **SpotMobile1703-ARM** artifact once the build completes.
3. On your Windows 10 Mobile 1703 phone, enable **Developer Mode** (*Settings → Update & security → For developers*).
4. Install `SpotMobile1703.cer` (if prompted / via Device Portal) and sideload the `.appxbundle` via **Device Portal** or **File Explorer**.
5. Open the app, go to **settings**, and paste your Spotify OAuth token.
