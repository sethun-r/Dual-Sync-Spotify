using System.Net;
using System.Text.Json;
using DualSync.Network;

namespace DualSync.Music;

sealed class Spotify(HttpClient http, Authorization auth) : IPlayer
{
    Output[] outputs = [];
    public Output[] Outputs => outputs;
    public Output? Selected { get; private set; }
    public bool Available => auth.Connected && Selected != null;
    long blockedUntil;

    async Task<JsonElement> Api(string path, CancellationToken token, bool put = false, object? body = null)
    {
        if (Time.Now < Interlocked.Read(ref blockedUntil))
            throw new InvalidOperationException("Spotify has limited requests. Please wait before trying again.");
        string bearer = await auth.Token(token);
        for (var attempt = 0; ; attempt++)
        {
            using var req = new HttpRequestMessage(put ? HttpMethod.Put : HttpMethod.Get,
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
                    HttpStatusCode.Forbidden => "Spotify denied access. Check Premium, the app's user allowlist and player permissions.",
                    HttpStatusCode.Unauthorized => "Spotify sign-in expired. Reconnect in Settings.",
                    HttpStatusCode.NotFound when path.StartsWith("tracks/") => "Spotify couldn't find this track.",
                    HttpStatusCode.NotFound => "Open Spotify on this computer, play a song briefly and refresh players.",
                    HttpStatusCode.TooManyRequests => "Spotify request limit reached. Waiting before retrying.",
                    _ => $"Spotify returned HTTP {(int)res.StatusCode}. Try again later."
                });
            if (put || res.StatusCode == HttpStatusCode.NoContent) return default;
            using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(token));
            return doc.RootElement.Clone();
        }
    }

    public void Clear() { outputs = []; Selected = null; }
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

    static Song? Read(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("id", out var key)
            || !Song.Valid(key.GetString()) || !item.TryGetProperty("album", out var album)
            || (item.TryGetProperty("is_playable", out var can) && can.ValueKind == JsonValueKind.False)) return null;
        string? cover = null;
        if (album.TryGetProperty("images", out var images) && images.GetArrayLength() > 0)
        {
            var url = images[0].GetProperty("url").GetString();
            if (url?.StartsWith("https://i.scdn.co/image/", StringComparison.Ordinal) == true) cover = url;
        }
        return new(key.GetString()!, item.GetProperty("name").GetString() ?? "Track",
            string.Join(", ", item.GetProperty("artists").EnumerateArray().Select(a => a.GetProperty("name").GetString())),
            cover, item.GetProperty("duration_ms").GetInt32());
    }
    public async Task<Song[]> Search(string query, CancellationToken token)
    {
        if (query.Length is < 1 or > 250) throw new InvalidOperationException("Enter a song, artist or Spotify track link.");
        if (Song.Parse(query) is { } id)
        {
            var single = Read(await Api("tracks/" + id, token));
            return single == null ? [] : [single];
        }
        var data = await Api("search?type=track&limit=10&q=" + Uri.EscapeDataString(query), token);
        return data.GetProperty("tracks").GetProperty("items").EnumerateArray().Select(Read).OfType<Song>().ToArray();
    }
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
        return new(track, pos, data.GetProperty("is_playing").GetBoolean(), (sent + Time.Now) / 2);
    }
    public async Task Apply(Cue cue, CancellationToken token)
    {
        if (!cue.Valid) throw new InvalidOperationException("Invalid playback request.");
        var player = Selected ?? throw new InvalidOperationException("Select this computer in Settings.");
        var device = "device_id=" + Uri.EscapeDataString(player.Id);
        switch (cue.Action)
        {
            case "play":
                await Api("me/player/play?" + device, token, true,
                    new { uris = new[] { "spotify:track:" + cue.Id }, position_ms = cue.Position });
                break;
            case "resume":
                await Api("me/player/play?" + device, token, true);
                break;
            case "pause":
                await Api("me/player/pause?" + device, token, true);
                break;
            case "seek":
                await Api("me/player/seek?" + device + "&position_ms=" + cue.Position, token, true);
                break;
            default: throw new InvalidOperationException("Unsupported Spotify command.");
        }
    }
}
