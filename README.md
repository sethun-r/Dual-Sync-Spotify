# Dual Sync

[**Install for Windows x64**](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest/download/DualSync-Setup-win-x64.exe) · [Portable ZIP](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest/download/DualSync-Spotify-win-x64.zip) · [Latest release](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest) · [What changed](CHANGELOG.md)

Listen together on Windows laptops over Wi-Fi. Choose a track on the host and each laptop plays it through its own Spotify Premium account. The host sends playback commands and timing over your local network. Spotify supplies the music directly to each player.

This is a separate project from [the original DualSync](https://github.com/sethun-r/dualsync). There is no audio capture, audio driver, virtual cable or Ethernet setup.

## Installation guide

Choose the **Windows x64 installer** for Start menu and desktop shortcuts. The installer and portable downloads both include .NET.

Before you start, connect both laptops to the same private Wi-Fi network with internet access. Open [Spotify Desktop](https://www.spotify.com/download/windows/) on each laptop and sign in with **a different Spotify Premium account on each one**.

### 1. Download the installer

Download [DualSync-Setup-win-x64.exe](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest/download/DualSync-Setup-win-x64.exe) from [Releases](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest). You can copy the same installer to the other laptop. The Windows files are unsigned, so Windows may show a publisher warning. Each release includes `SHA256SUMS.txt` for verifying the downloads.

### 2. Install on each laptop

1. If Dual Sync is running, select **Quit Dual Sync** in the sidebar. Closing the window alone can leave the app running briefly.
2. Double-click **DualSync-Setup-win-x64.exe**, select **Install**, then **Finish**. Setup installs for the current Windows user under `%LOCALAPPDATA%\Programs\DualSyncSpotify`.
3. Double-click **Dual Sync** on the desktop or press the Windows key and search for **Dual Sync**. The app opens in an Edge window or your default browser. It only starts when you launch it.

**Upgrading from the portable app?** Run the installer once on each laptop and use the new shortcuts. You can reuse your Spotify Client ID and saved sign-in. Setup leaves the old portable copy in its original folder.

**Updating or restoring shortcuts?** Quit Dual Sync and run the latest installer again. If you need playlist access, choose **Settings → Enable playlists** while outside a room and select your player after signing in.

**Removing the app?** To clear local sign-in and pins, use **Settings → Disconnect Spotify** first. Quit Dual Sync, then open **Windows Settings → Apps → Installed apps → Dual Sync (Spotify) → Uninstall**. This removes the installed copy and both shortcuts. The uninstaller leaves your account data alone.

**Prefer a portable copy?** Extract [DualSync-Spotify-win-x64.zip](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest/download/DualSync-Spotify-win-x64.zip) or download [DualSync.exe](https://github.com/sethun-r/Dual-Sync-Spotify/releases/latest/download/DualSync.exe) and run it directly. These versions skip shortcut creation. To update a portable copy, quit the app and replace the executable.

### 3. Register one Spotify app for both laptops

If you already have a Client ID for Dual Sync and both accounts have access, skip to [Connect each laptop](#4-connect-each-laptop).

1. Open the [Spotify developer dashboard](https://developer.spotify.com/dashboard) and select **Create app**.
2. Enter **Dual Sync** as the name and a short description, such as “Play the same song on my laptops over Wi-Fi.” Select **Web API** if prompted.
3. Add this exact **Redirect URI**, review the developer terms and save the app.

   ```text
   http://127.0.0.1:47911/callback
   ```

4. Open **User Management**. Enter the other listener’s full name and the exact email address on their Spotify account, then click **Add user**. The app owner already has access.
5. Copy the **Client ID** from the app overview. Keep the client secret private. Dual Sync only needs the public ID.

### 4. Connect each laptop

1. In Dual Sync, open **Settings**, paste the **same Client ID** on both laptops and optionally tick **Include playlist access** to browse saved playlists and edit private ones on that laptop. Select **Connect Spotify**.
2. On each laptop, authorize the account signed in to Spotify Desktop on that laptop.
3. Under **Play on this computer**, choose the local laptop and click **Use this player**. If it is missing, play a song briefly in Spotify Desktop and click **Refresh** in Dual Sync.
4. When both laptops show **Ready**, [start your first room](#listen-together). Choose the player again each time you launch Dual Sync.

[Spotify app setup](https://developer.spotify.com/personal/documentation/web-api/concepts/apps) · [User management](https://developer.spotify.com/personal/documentation/web-api/concepts/user-management) · [Authorization with PKCE](https://developer.spotify.com/personal/documentation/web-api/tutorials/user-authorization-with-pkce)

## Listen together

1. On the host, choose **Start a room**. Share the displayed code privately.
2. On each guest, choose **Join a room**, select the discovered host and enter the code. If discovery fails, type the host IP displayed next to the code. Allow the app on your trusted private network if Windows prompts.
3. Wait for each laptop to show **Connected**. Use **Search** on the host to look up a song or paste a Spotify track URL. Press play in Dual Sync. Let the first song play for a few seconds so each laptop can measure its startup time.
4. Pause, resume or seek with the bottom controls. Add a song to the local queue with the plus button and use Next to play it. Previous goes back through tracks selected here. The queue clears when the window closes.
5. If a player falls behind, press **Resync** on the host. Leave **Settings → Follow host and correct drift** enabled on both laptops for automatic checks. If one speaker consistently sounds late, [adjust guest timing](#adjust-guest-timing). Leave the room to stop following. Spotify can continue playing independently.

## Search, pins and playlists

Press **Ctrl+K** to focus the search bar. Choose **Songs** or **Playlists** and enter a name, paste a Spotify track or playlist link, or press Enter to search immediately. Click the pin beside a result to save it. The **Pinned** tab and the pin at the right of the search bar open your saved items.

![A sample Dual Sync playlist sorted by date added](docs/playlist.png)

| In Dual Sync | What to do |
| --- | --- |
| See your Spotify playlists | Enable playlist access, choose **Playlists** and clear the search box. Click a playlist to open it. Some Spotify playlists do not expose their tracks to the app. |
| Create a playlist | Choose **Playlists → New playlist**. The new playlist is private and saved to Spotify. |
| Add a song | Choose the **Add to playlist** icon next to a track. Choose a private playlist you own or create one. The plain **+** adds the song to the local queue. |
| Filter or sort | Type inside a playlist or Pinned to filter by song, artist, album or creator. Use **Sort by** and the arrow to change direction. Sorting leaves the playlist order on Spotify unchanged. |
| Start a list | On the host, **Play all** plays the visible selection in order. Keep the window open. **Queue all** adds those tracks to the manual queue without interrupting playback. |

Sorting, filtering, **Play all** and **Queue all** apply to loaded songs. Use **Load more** first for a longer list. Play all leaves any earlier manual queue entries available for **Next**. Choosing a different song manually ends automatic advance.

## Timing and limitations

| Recent Wi-Fi measurements | Countdown |
| --- | --- |
| All guests at or below 30 ms round trip, stable samples | 100 ms |
| Any slower guest, latency spread above 15 ms, missed or stale probes | 500 ms |
| Clock sync pending or guest just disconnected | Wait before starting |

The host probes each guest every 650 ms and estimates the clock difference from four timestamps. The **Wi-Fi delay** is the minimum time before sending a command to Spotify. Each guest receives a deadline in its own clock. Retries keep that deadline. Guests that miss a probe fall back to the longer countdown. Lost guests first show a warning, then age out after 16 seconds.

Each laptop estimates how long Spotify takes to start from the first reliable playback position. Dual Sync uses the median of up to five recent starts. If the host takes 80 ms and the guest takes 260 ms, the guest gets Play 180 ms earlier on the next song. **Devices** shows the planned difference relative to the host, capped at 450 ms in either direction. Both players can start at the beginning of the song.

Dual Sync checks again after starting, resuming or seeking during playback. If the estimated gap is at least 80 ms and large enough to distinguish from the uncertainty in both readings, the guest can seek to catch up or move back. Later checks run about every five seconds, with a 300 ms threshold and a cooldown to avoid repeated jumps. **Resync** bypasses these thresholds. Songs started directly in Spotify can only be followed after the host detects them.

### Adjust guest timing

The [Spotify playback API](https://developer.spotify.com/documentation/web-api/reference/start-a-users-playback) reports playback progress. Dual Sync cannot hear your speakers. Internet delays, player buffering and Bluetooth can still cause echo.

1. Update both laptops and start a couple of songs from Dual Sync. Leave **Follow host and correct drift** on.
2. If you still hear an echo, open **Settings → Guest timing** on the guest. If the guest sounds late, try **+10 ms**. If it sounds early, try **−10 ms**. The slider covers −300 to +300 ms.
3. Choose **Save timing**, then **Resync** on the host or start another song. Repeat in small steps. When changing speakers, use **Reset to zero** and **Save timing** to clear the adjustment.

Windows saves timing for the last selected player in `%LOCALAPPDATA%\DualSyncSpotify\timing.json` with a hash of its device ID. On startup, samples older than a day are ignored. The speaker adjustment stays until you change it or disconnect Spotify. The room receives the estimated startup time and guest adjustment. The timing file contains no track history or account credentials.

Use normal Spotify tracks available to all accounts. Local files, podcasts, unavailable tracks, private sessions and restricted players may not work. If Spotify returns 403, verify Premium and the developer app allowlist. A 429 pauses API requests. Wi-Fi client isolation or a firewall can block discovery or control. The app never changes network or firewall settings.

## Privacy

Intended for personal use on trusted Wi-Fi. Room discovery advertises a computer name and IP. Room messages use AES-GCM with a fresh shared invite code. Anyone holding it can participate. End and recreate the room to rotate it. Local control uses IPv4 UDP port 47930. The window and OAuth callback listen on 127.0.0.1 port 47911 only.

Each laptop signs in with OAuth PKCE. Spotify credentials stay local. On Windows the refresh token is protected for the current user with Windows DPAPI under `%LOCALAPPDATA%\DualSyncSpotify`. Pins store song and playlist details in this browser on this laptop, grouped by account. **Disconnect Spotify** removes the saved token and clears this account’s pins in the current browser. Playlists you create on Spotify stay in your account. The optional playlist permissions are `playlist-read-private`, `playlist-read-collaborative` and `playlist-modify-private`. [Revoke permission at Spotify](https://www.spotify.com/account/apps/) to invalidate access. Use **Quit Dual Sync** to stop immediately. After all windows close, the local app exits after roughly three minutes.

## Develop and test

Install the .NET 8 SDK. The JavaScript checks also use Node.js 20 or later. No external NuGet or npm dependencies are required.

```powershell
dotnet run --project tests/DualSync.Tests -c Release
node --test tests/catalog.test.cjs
dotnet run --project src/DualSync
./scripts/publish.ps1
./scripts/smoke.ps1
```

To build the setup program locally on Windows, install [Inno Setup 7](https://jrsoftware.org/inno-setup/downloads) and run `./scripts/build-installer.ps1` after publishing. Pass `-Compiler` with the full path to `ISCC.exe` if it is installed in a custom location. The output is `publish/DualSync-Setup-win-x64.exe`.

The tests run without credentials. They cover the clock, adaptive delay, simulated Spotify HTTP responses, playlist permissions, pin storage, sorting, authentication, replay handling and real UDP loopback rooms. Simulated players exercise faster and slower guests, delayed replies, stale progress, startup correction, later starts and manual speaker adjustments. The Windows workflow launches both the portable and installed executables, checks the UI and local API, verifies both shortcut targets, tests an in-place upgrade and checks removal on a clean test account. Sign-in and audible alignment still need a test with real Premium accounts and speakers.

### Publishing a release

Update the project version and put the matching version heading and release notes in [CHANGELOG.md](CHANGELOG.md). For a stable release, use a commit message on `main` of exactly `Release Dual Sync vX.Y.Z`, replacing `X.Y.Z` with the project version. The workflow tests the app and installer, publishes that version’s changelog section and verifies the installer, portable EXE and ZIP against their SHA-256 checksums. It leaves existing tags untouched. Regular commits, pull requests and manual builds produce a [Windows build artifact](https://github.com/sethun-r/Dual-Sync-Spotify/actions/workflows/build.yml) only.

Spotify and the [Spotify icon](https://developer.spotify.com/documentation/design) belong to Spotify. Dual Sync is an independent project and is not endorsed by Spotify.
