## Dual Sync v1.1.2

[**Download the Windows x64 installer**](https://github.com/sethun-r/Dual-Sync-Spotify/releases/download/v1.1.2/DualSync-Setup-win-x64.exe) · [Portable ZIP](https://github.com/sethun-r/Dual-Sync-Spotify/releases/download/v1.1.2/DualSync-Spotify-win-x64.zip) · [Installation guide](https://github.com/sethun-r/Dual-Sync-Spotify#installation-guide)

### Playback timing

- Dual Sync now checks for smaller gaps just after playback starts. Previously, a laptop could stay 180 ms behind for the entire song.
- Each laptop learns how long its Spotify player takes to start. On later songs, the host sends Play to slower players first. **Devices** shows the planned difference for each guest.
- Guests wait for the right track before correcting playback. A delayed response or an old track showing up briefly should no longer send the room back to the previous song. Ending the room cancels pending starts.
- **Settings → Guest timing** lets you compensate for speaker delay by up to 300 ms in either direction. Resync and seeking respect the adjustment.

### Update both laptops

Choose **Quit Dual Sync** on each laptop, run the installer, then select each local Spotify player again. Keep your existing Client ID. Start songs from Dual Sync with **Follow host and correct drift** enabled on both laptops.

The first song provides a timing sample. Let it play for a few seconds, then try another. If the guest still sounds late, try **+10 ms** on that laptop. If it sounds early, try **−10 ms**. Choose **Save timing**, then **Resync** on the host. Spotify reports playback progress, so the app cannot directly measure sound from the speakers.

## Dual Sync v1.1.1

[**Download the Windows x64 installer**](https://github.com/sethun-r/Dual-Sync-Spotify/releases/download/v1.1.1/DualSync-Setup-win-x64.exe) · [Installation guide](https://github.com/sethun-r/Dual-Sync-Spotify#installation-guide)

### Windows installer

- Setup adds **Dual Sync** to the **Start menu** and **desktop** for the current Windows user. You can open it from either shortcut. Automatic launch at sign-in stays off.
- Run setup again to update the installed copy or restore missing shortcuts. Windows **Installed apps** now includes **Dual Sync (Spotify)** for removal.
- The portable EXE and ZIP are still available. They run directly without creating shortcuts.

### Upgrading from v1.1.0

Choose **Quit Dual Sync** on each laptop, run **DualSync-Setup-win-x64.exe**, then select **Install → Finish**. Use the new shortcuts from now on. The installer leaves your portable copy, Spotify sign-in and local pins in place. Keep your existing Client ID. The Windows files are unsigned.

This update changes how you install Dual Sync. Music search, playlists and Wi-Fi playback work as in [v1.1.0](https://github.com/sethun-r/Dual-Sync-Spotify/releases/tag/v1.1.0).

## Dual Sync v1.1.0

[Download for Windows x64](https://github.com/sethun-r/Dual-Sync-Spotify/releases/download/v1.1.0/DualSync-Spotify-win-x64.zip) · [Installation guide](https://github.com/sethun-r/Dual-Sync-Spotify#installation-guide)

### New in this release

- **Search** now has Songs, Playlists and Pinned tabs. Press **Ctrl+K** to focus the search bar, type a name or paste a Spotify link. Use **Load more** to include additional results.
- **Pins** keep favorite songs and playlists together on this laptop, separately for each account. Click the pin in the search bar to open them. Click a green pin to remove it.
- **Playlists** let you browse your saved lists, filter their songs, create private Spotify playlists and add songs to private playlists you own. Dual Sync skips unavailable tracks and flags playlists Spotify won't open.
- **Sorting** works in both directions. Sort songs by title, artist, album or duration. Inside a playlist you can also sort by date added or restore playlist order. Sort playlists by title, creator or song count. The order you choose only affects Dual Sync.
- **Play all** plays the loaded, filtered songs in the order shown. Keep the host window open for automatic advance. **Queue all** appends those songs to the manual queue without starting playback.

![Dual Sync showing a pinned playlist, sorted by date added, with sample tracks](https://raw.githubusercontent.com/sethun-r/Dual-Sync-Spotify/v1.1.0/docs/playlist.png)

### Installing the update

Quit Dual Sync on both laptops, extract the ZIP and replace each copy of `DualSync.exe`. The standalone EXE is the same app. Keep your existing Spotify Client ID. The portable Windows build is unsigned.

For saved playlists and playlist editing, leave the room and select **Settings → Enable playlists** on the laptop where you want those features. Approve the extra Spotify permissions and select the local player again. New users can tick **Include playlist access** during sign-in. This is optional for song search and pins. Disconnecting Spotify clears the current account’s pins in that browser.

### Earlier in v1.0.0

The original Spotify edition introduced Wi-Fi room discovery and codes, playback through separate Premium accounts, a 100 or 500 ms countdown based on connection quality, track search, manual queue controls, drift correction and Resync. The README also gained a two-laptop installation and upgrade guide.

### Verification

The checks cover 73 .NET cases, six JavaScript tests, a host and two simulated guests over loopback, and startup of the packaged app on Windows. Browser checks used sample Spotify responses. Live Spotify authorization, playlist changes and audible timing on two physical laptops still need a real-world test. The countdown schedules commands and cannot guarantee zero echo.
