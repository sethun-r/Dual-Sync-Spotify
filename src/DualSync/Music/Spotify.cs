using System.Net;
using System.Text.Json;
using DualSync.Network;

namespace DualSync.Music;

sealed partial class Spotify(HttpClient http, Authorization auth) : IPlayer
{
    Output[] outputs = [];
    public Output[] Outputs => outputs;
    public Output? Selected { get; private set; }
    public bool Available => auth.Connected && Selected != null;
    long blockedUntil;

    async Task<JsonElement> Api(string path, CancellationToken token, HttpMethod? method = null, object? body = null)
    {
        if (Time.Now < Interlocked.Read(ref blockedUntil))
            throw new InvalidOperationException("Spotify has limited requests. Please wait before trying again.");
        string bearer = await auth.Token(token);
        for (var attempt = 0; ; attempt++)
        {
            using var req = new HttpRequestMessage(method ?? HttpMethod.Get,
                "https://api.spotify.com/v1/" + path);
            req.Headers.Authorization = new("Bearer", bearer);
            if (body != null) req.Content = JsonContent.Create(body);
            using var res = await http.SendAsync(req, token);
            if (res.StatusCode == HttpStatusCode.Unauthorized && attempt == 0)
            {
                bearer = await auth.Token(token, bearer);
                continue;
            }
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var delay = res.Headers.RetryAfter?.Delta?.TotalSeconds ?? 60;
                Interlocked.Exchange(ref blockedUntil, Time.Now + (long)(Math.Max(1, delay) * 1_000_000));
            }
            if (!res.IsSuccessStatusCode)
                throw new InvalidOperationException(res.StatusCode switch
                {
                    HttpStatusCode.Forbidden or HttpStatusCode.NotFound when path.StartsWith("playlists/") =>
                        "Spotify did not grant access to this playlist. Try a playlist you own or collaborate on.",
                    HttpStatusCode.Forbidden when path.StartsWith("me/playlists") =>
                        "Enable playlist access in Settings and check your Spotify app’s user list.",
                    HttpStatusCode.Forbidden => "Spotify denied access. Check Premium, the app's user allowlist and player permissions.",
                    HttpStatusCode.Unauthorized => "Spotify sign-in expired. Reconnect in Settings.",
                    HttpStatusCode.NotFound when path.StartsWith("tracks/") => "Spotify couldn't find this track.",
                    HttpStatusCode.NotFound => "Open Spotify on this computer, play a song briefly and refresh players.",
                    HttpStatusCode.TooManyRequests => "Spotify request limit reached. Waiting before retrying.",
                    _ => $"Spotify returned HTTP {(int)res.StatusCode}. Try again later."
                });
            if (method == HttpMethod.Put || res.StatusCode == HttpStatusCode.NoContent) return default;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(token));
            return doc.RootElement.Clone();
        }
    }

    public void Clear() { outputs = []; Selected = null; profile = null; }
    public async Task Refresh(CancellationToken token)
    {
        var data = await Api("me/player/devices", token);
        outputs = data.GetProperty("devices").EnumerateArray()
            .Where(d => d.GetProperty("type").GetString()?.Equals("Computer", StringComparison.OrdinalIgnoreCase) == true
                        && !d.GetProperty("is_restricted").GetBoolean() && !string.IsNullOrEmpty(d.GetProperty("id").GetString()))
            .Select(d => new Output(d.GetProperty("id").GetString()!, d.GetProperty("name").GetString() ?? "Computer",
                                     d.GetProperty("is_active").GetBoolean())).ToArray();
        Selected = outputs.FirstOrDefault(x => x.Id == Selected?.Id);
    }
    public void Select(string id) => Selected = outputs.FirstOrDefault(x => x.Id == id)
        ?? throw new InvalidOperationException("Refresh players and choose this computer.");

    public async Task<Playing?> Current(CancellationToken token)
    {
        var selected = Selected;
        if (selected == null) return null;
        var sent = Time.Now;
        var data = await Api("me/player", token);
        if (data.ValueKind != JsonValueKind.Object || data.GetProperty("device").GetProperty("id").GetString() != selected.Id
            || !data.TryGetProperty("progress_ms", out var progress) || progress.ValueKind != JsonValueKind.Number
            || !progress.TryGetInt32(out var pos) || Read(data.GetProperty("item")) is not { } track)
            return null;
        long received = Time.Now;
        return new(track, pos, data.GetProperty("is_playing").GetBoolean(), (sent + received) / 2,
            (int)Math.Min(60_000, (received - sent) / 2000));
    }
    public async Task Apply(Cue cue, CancellationToken token)
    {
        if (!cue.Valid) throw new InvalidOperationException("Invalid playback request.");
        var player = Selected ?? throw new InvalidOperationException("Select this computer in Settings.");
        var device = "device_id=" + Uri.EscapeDataString(player.Id);
        switch (cue.Action)
        {
            case "play":
                await Api("me/player/play?" + device, token, HttpMethod.Put,
                    new { uris = new[] { "spotify:track:" + cue.Id }, position_ms = cue.Position });
                break;
            case "resume":
                await Api("me/player/play?" + device, token, HttpMethod.Put);
                break;
            case "pause":
                await Api("me/player/pause?" + device, token, HttpMethod.Put);
                break;
            case "seek":
                await Api("me/player/seek?" + device + "&position_ms=" + cue.Position, token, HttpMethod.Put);
                break;
            default: throw new InvalidOperationException("Unsupported Spotify command.");
        }
    }
}
