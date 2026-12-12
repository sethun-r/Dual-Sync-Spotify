# Dual Sync

Listen together on Windows laptops over Wi-Fi. Choose a track on the host and each laptop plays it through its own Spotify Premium account. The host sends playback commands and timing over your local network. Spotify supplies the music directly to each player.

This is a separate project from [the original DualSync](https://github.com/sethun-r/dualsync). There is no audio capture, audio driver, virtual cable or Ethernet setup.

## Installation guide

Dual Sync is a **portable Windows x64 app**. It includes .NET, so you can run it without an installer or a separate runtime download.

Before you start, connect both laptops to the same private Wi-Fi network with internet access. Open [Spotify Desktop](https://www.spotify.com/download/windows/) on each laptop and sign in with **a different Spotify Premium account on each one**.

### 1. Download the Windows app

1. Sign in to GitHub and open [Windows builds](https://github.com/sethun-r/Dual-Sync-Spotify/actions/workflows/build.yml).
2. Open the latest successful run on `main` marked with a green check.
3. Scroll to **Artifacts** and click **DualSync-Spotify-win-x64**. Save the ZIP on both laptops. You can also download it once and copy it to the other laptop.

If the ZIP contains `src` and `tests` folders, you downloaded the source code. Use the **Artifacts** download above to get the executable.

### 2. Run Dual Sync on each laptop

1. Close any running copy of DualSync. You can keep the original app in its own folder.
2. In File Explorer, right-click `DualSync-Spotify-win-x64.zip` and select **Extract All**.
3. Choose a separate folder such as `Documents\Dual Sync Spotify` and click **Extract**.
4. Open the extracted folder and double-click **DualSync.exe**. The app opens in an Edge window or your default browser. The build is unsigned, so Windows may show a publisher warning.

**To update Dual Sync later**, choose **Quit Dual Sync** on both laptops. Extract the new ZIP into the same `Dual Sync Spotify` folder on each laptop and replace `DualSync.exe`. Reuse your existing Spotify developer app and Client ID.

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

1. In Dual Sync, open **Settings**, paste the **same Client ID** on both laptops and select **Connect Spotify**.
2. On each laptop, authorize the account signed in to Spotify Desktop on that laptop.
3. Under **Play on this computer**, choose the local laptop and click **Use this player**. If it is missing, play a song briefly in Spotify Desktop and click **Refresh** in Dual Sync.
4. When both laptops show **Ready**, [start your first room](#listen-together). Choose the player again each time you launch Dual Sync.

[Spotify app setup](https://developer.spotify.com/personal/documentation/web-api/concepts/apps) · [User management](https://developer.spotify.com/personal/documentation/web-api/concepts/user-management) · [Authorization with PKCE](https://developer.spotify.com/personal/documentation/web-api/tutorials/user-authorization-with-pkce)

## Listen together

1. On the host, choose **Start a room**. Share the displayed code privately.
2. On each guest, choose **Join a room**, select the discovered host and enter the code. If discovery fails, type the host IP displayed next to the code. Allow the app on your trusted private network if Windows prompts.
3. Wait for each laptop to show **Connected**. Use **Search** on the host to look up a song or paste a Spotify track URL. Press play in Dual Sync to use the shared countdown.
4. Pause, resume or seek with the bottom controls. Add a song to the local queue with the plus button and use Next to play it. Previous goes back through tracks selected here. The queue is manual and clears when the window closes.
5. If a player falls behind, press **Resync** on the host. **Settings → Follow host and correct drift** controls periodic checks. Leave the room to stop following. Spotify can continue playing independently.

## Timing and limitations

| Recent Wi-Fi measurements | Countdown |
| --- | --- |
| All guests at or below 30 ms round trip, stable samples | 100 ms |
| Any slower guest, latency spread above 15 ms, missed or stale probes | 500 ms |
| Clock sync pending or guest just disconnected | Wait before starting |

The host probes each guest every 650 ms and estimates the clock difference from four timestamps. Each guest receives the same deadline translated to its local clock. Commands are acknowledged and retried with the original deadline. Guests that miss a probe fall back to the longer countdown. Lost guests first show a warning, then age out after 16 seconds.

**These are command deadlines.** The [Spotify playback API](https://developer.spotify.com/documentation/web-api/reference/start-a-users-playback) accepts a track and a position. It has no guaranteed start time or fully buffered signal. Internet latency, Spotify and speakers can still introduce echo. Dual Sync checks playback about every five seconds during a room and requests a correction for estimated differences of at least 300 ms, with a cooldown. It cannot measure the sound leaving the speakers. Starting in Spotify directly means guests catch up after the host reports the new playback state.

Use normal Spotify tracks available to all accounts. Local files, podcasts, unavailable tracks, private sessions and restricted players may not work. If Spotify returns 403, verify Premium and the developer app allowlist. A 429 pauses API requests. Wi-Fi client isolation or a firewall can block discovery or control. The app never changes network or firewall settings.

## Privacy

Intended for personal use on trusted Wi-Fi. Room discovery advertises a computer name and IP. Room messages use AES-GCM with a fresh shared invite code. Anyone holding it can participate. End and recreate the room to rotate it. Local control uses IPv4 UDP port 47930. The window and OAuth callback listen on 127.0.0.1 port 47911 only.

Each laptop signs in with OAuth PKCE. Spotify credentials stay local. On Windows the refresh token is protected for the current user with Windows DPAPI under `%LOCALAPPDATA%\DualSyncSpotify`. **Disconnect Spotify** removes the saved token. [Revoke permission at Spotify](https://www.spotify.com/account/apps/) to invalidate access. Use **Quit Dual Sync** to stop immediately. After all windows close, the local app exits after roughly three minutes.

## Develop and test

Install the .NET 8 SDK. No external NuGet or npm dependencies are required.

```powershell
dotnet run --project tests/DualSync.Tests -c Release
dotnet run --project src/DualSync
./scripts/publish.ps1
./scripts/smoke.ps1
```

The tests run without credentials. They cover the clock, adaptive delay, simulated Spotify HTTP responses, authentication, replay handling and a real UDP loopback room with two guests. The Windows workflow also launches the packaged executable and checks the UI and local API. Sign-in and audible alignment still need a test with real Premium accounts and speakers.

Spotify and the [Spotify icon](https://developer.spotify.com/documentation/design) belong to Spotify. Dual Sync is an independent project and is not endorsed by Spotify.
