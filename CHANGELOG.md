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
