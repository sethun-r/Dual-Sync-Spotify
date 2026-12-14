using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DualSync.Music;
using DualSync.Network;
using Microsoft.AspNetCore.WebUtilities;
using Auth = DualSync.Music.Authorization;

int checks = 0;
void Check(bool value, string label)
{
    if (!value) throw new Exception("Failed: " + label);
    Console.WriteLine("PASS " + label);
    checks++;
}
async Task Reject(Func<Task> fn, string name)
{
    try { await fn(); }
    catch (InvalidOperationException) { Check(true, name); return; }
    throw new Exception("Expected failure: " + name);
}
async Task Wait(Func<bool> ready, string name, int max = 5500)
{
    for (var i = 0; i < max / 25 && !ready(); i++) await Task.Delay(25);
    Check(ready(), name);
}
const string id = "abcdef0123456789abcdAB";
var cue = new Cue("play", id, 0, true);
Check(Song.Parse("spotify:track:" + id) == id && Song.Parse("https://open.spotify.com/track/" + id + "?si=test") == id, "Track URIs and links");
Check(Song.Parse("https://other.example/track/" + id) == null && !Song.Valid(null), "Unrelated links ignored");
Check(cue.Valid && !(cue with { Action = "other" }).Valid && !(cue with { Position = -1 }).Valid, "Cue validation");
var key = Wire.Key(Wire.Invite());
var packed = Wire.Seal(key, new("cue", Guid.NewGuid(), Command: cue));
Check(Wire.Open(key, packed)?.Command == cue && !Encoding.UTF8.GetString(packed).Contains(id), "Encrypted cue round trip");
Check(Wire.Open(Wire.Key(Wire.Invite()), packed) == null, "Wrong code rejected");
packed[^1] ^= 1;
Check(Wire.Open(key, packed) == null && Wire.Open(key, new byte[1401]) == null && Wire.Open(key, []) == null, "Tampering and malformed packets rejected");
var wifi = new Link("Test", "192.168.4.9", "255.255.255.0");
Check(wifi.Broadcast.ToString() == "192.168.4.255" && !wifi.Contains(IPAddress.Parse("192.168.5.1")), "Wi-Fi subnet filter");
Check(Link.All().All(l => l.Contains(l.Address)), "Adapter listing");
var fast = new Timing();
long now = 10_000_000;
Timing Clock(int rtt, int offset = 0)
{
    var link = new Timing();
    for (int i = 3; i >= 1; i--)
    {
        long a = now - i * 200_000;
        long b = a + offset + rtt / 2;
        link.Add(a, b, b + 100, a + rtt + 100);
    }
    return link;
}
Check(!fast.Locked && !fast.Fast(now) && !fast.Add(15, 10, 12, 14), "No lock from invalid timestamps");
fast = Clock(30000, 4_000_000);
Check(fast.Locked && fast.Offset == 4_000_000 && fast.Ping == 30, "Four-timestamp offset and RTT");
Check(Timing.Countdown([fast, Clock(3_000, -2_000_000)], now) == 100, "30 ms is fast when stable");
Check(Timing.Countdown([fast, Clock(30_002)], now) == 500, "Slowest peer sets 500 ms");
Check(Timing.Countdown([fast], now + 2_000_000) == 500, "Stale samples trigger long delay");
var jitter = Clock(4000);
jitter.Add(now, now + 12000, now + 12000, now + 24000);
Check(!jitter.Fast(now + 24000), "Jitter triggers long delay");
fast.Missed(now);
Check(!fast.Fast(now), "Lost probe triggers long delay");
var song = new Song(id, "Example", "Artist", null, 165000);
var playing = new Playing(song, 1000, true, now);
var observed = cue with { Action = "observe", Position = 1100 };
Check(playing.AtTime(now + 100_000) == 1100 && playing.AtTime(now + 200_000_000) == 165000, "Playhead extrapolation and duration cap");
Check(Conductor.Correction(playing, observed, now, false) == null, "Ignore small playhead errors");
Check(Conductor.Correction(playing, observed, now, true)?.Action == "seek", "Explicit resync");
Check(Conductor.Correction(playing, observed with { Position = 1600 }, now, false)?.Action == "seek", "Correct substantial drift");
Check(Conductor.Correction(null, observed, now, false)?.Action == "play" &&
      Conductor.Correction(playing, observed with { Running = false }, now, false)?.Action == "pause", "Late join and pause correction");

// HTTP contract tests with no real Spotify account or network calls.
var transport = new Stub();
using var http = new HttpClient(transport);
var auth = new Auth(http, "http://127.0.0.1:47911/callback");
var url = new Uri(auth.Begin(new string('b', 32)));
var parameters = QueryHelpers.ParseQuery(url.Query);
string state = parameters["state"].ToString();
Check(url.Host == "accounts.spotify.com" && parameters["code_challenge_method"] == "S256" &&
      !parameters.ContainsKey("client_secret"), "PKCE sign-in");
await Reject(() => auth.Complete("bad", "code"), "OAuth state checked before exchange");
transport.Reply("""{"access_token":"fake","refresh_token":"mock","expires_in":3600}""");
await auth.Complete(state, "mock");
var values = QueryHelpers.ParseQuery(transport.Body!);
Check(WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(values["code_verifier"].ToString()))) == parameters["code_challenge"],
      "Verifier matches challenge");
await Reject(() => auth.Complete(state, "code"), "OAuth state can be used once");
var player = new Spotify(http, auth);
var ct = CancellationToken.None;
await Reject(() => player.Apply(cue, ct), "No playback without explicit player");
transport.Reply("""{"devices":[{"type":"Computer","is_restricted":false,"name":"PC","id":"abcd","is_active":true},{"type":"Smartphone"},{"type":"Computer","is_restricted":true}]}""");
await player.Refresh(ct);
Check(player.Outputs.Length == 1 && !player.Available, "Only controllable computers offered");
player.Select("abcd");
transport.Reply("");
await player.Apply(cue, ct);
Check(transport.Url!.EndsWith("/me/player/play?device_id=abcd") && transport.Body!.Contains("spotify:track:" + id), "Targeted playback by URI");
foreach (var action in new[] { "pause", "resume", "seek" })
{
    transport.Reply("");
    await player.Apply(cue with { Action = action, Position = 2400 }, ct);
    var expected = action == "resume" ? "play" : action;
    Check(transport.Url!.Contains("/" + expected + "?device_id=abcd") && (action != "seek" || transport.Url.Contains("position_ms=2400")), "Player " + action);
}
var item = JsonSerializer.Serialize(new { id, name = "Test", artists = new[] { new { name = "Test artist" } }, album = new { images = Array.Empty<string>() }, duration_ms = 8000 });
transport.Reply("{\"tracks\":{\"items\":[" + item + ",null]}}");
Check((await player.Songs("Hello & hi", 0, ct)).Items.Single().Id == id && transport.Url!.Contains("%26"), "Escaped track search");
transport.Reply(item);
Check((await player.Songs("spotify:track:" + id, 0, ct)).Items.Single().Title == "Test", "Track link lookup");
transport.Reply("{\"device\":{\"id\":\"abcd\"},\"progress_ms\":125,\"is_playing\":true,\"item\":" + item + "}");
Check((await player.Current(ct))?.Position == 125, "Playback state");
transport.Reply("""{"device":{"id":"other"}}""");
Check(await player.Current(ct) == null, "Ignore unrelated devices");
transport.Reply("", 401);
transport.Reply("""{"access_token":"refreshed","expires_in":3600}""");
transport.Reply(item);
await player.Songs("spotify:track:" + id, 0, ct);
Check(transport.Bearer == "refreshed", "Refresh once on 401");
// Exercise the playlist API using the same authenticated HTTP stub.
const string listId = "0123456789abcdefghijkl";
var privateList = new { id = listId, name = "Night", owner = new { id = "owner", display_name = "DJ" }, @public = false, items = new { total = 12 } };
var otherList = privateList with { owner = new { id = "other", display_name = "Guest" } };
var publicList = privateList with { @public = true };
Check(!parameters["scope"].ToString().Contains("playlist") && !auth.CanReadPlaylists && !auth.CanEditPrivate, "Playlist access is opt-in");
await Reject(() => player.Playlists("", 0, ct), "Playlist library requires permission");
await Reject(() => player.CreatePlaylist("Test", ct), "Playlist creation requires permission");
await Reject(() => player.AddTrack(listId, id, ct), "Playlist additions require permission");
transport.Reply("""{"id":"first"}""");
var firstAccount = await player.PinKey(ct);
Check(firstAccount.Length == 64 && firstAccount == await player.PinKey(ct), "Stable opaque local pin namespace");
transport.Reply(JsonSerializer.Serialize(new { playlists = new { items = new object?[] { null, privateList }, total = 7, next = "https://example.org/invalid" } }));
var found = await player.Playlists("Rock & Roll", 2, ct);
Check(found is { Next: 4, Total: 7, Skipped: 1 } && found.Items.Single() is { Title: "Night", Owner: "DJ", Count: 12, Editable: false }
      && transport.Url!.Contains("type=playlist&limit=10&offset=2") && transport.Url.Contains("%26"), "Playlist search and raw result pagination");
foreach (var link in new[] { "spotify:playlist:" + listId, "https://open.spotify.com/intl-en/playlist/" + listId + "?si=1" })
{
    transport.Reply(JsonSerializer.Serialize(privateList));
    Check((await player.Playlists(link, 0, ct)).Items.Single().Id == listId && transport.Url!.Contains("playlists/" + listId + "?"), "Playlist link lookup");
}
await Reject(() => player.Songs("hi", -1, ct), "Invalid search offset rejected");
await Reject(() => player.PlaylistTracks("../me", 0, ct), "Invalid playlist ID rejected");
var oldSession = auth.Session;
var upgrade = QueryHelpers.ParseQuery(new Uri(auth.Begin(auth.ClientId, true)).Query);
Check(upgrade["scope"].ToString().Contains("playlist-read-private") && upgrade["scope"].ToString().Contains("playlist-modify-private")
      && !upgrade["scope"].ToString().Contains("playlist-modify-public"), "Upgrade requests only private writes");
transport.Reply("""{"access_token":"new","refresh_token":"mock","scope":"playlist-read-private playlist-modify-private playlist-read-collaborative","expires_in":3600}""");
await auth.Complete(upgrade["state"].ToString(), "mock");
Check(auth.CanReadPlaylists && auth.CanEditPrivate && auth.Session != oldSession, "Playlist permissions follow the approved scopes");
transport.Reply("""{"id":"owner","account_id":"account-20"}""");
Check(await player.PinKey(ct) != firstAccount, "Account switch uses a different pin namespace");
transport.Reply(JsonSerializer.Serialize(new { items = new[] { privateList, publicList, otherList } }));
var saved = await player.Playlists("", 50, ct);
Check(saved.Items.Select(l => l.Editable).SequenceEqual(new[] { true, false, false }) && transport.Url!.EndsWith("me/playlists?limit=50&offset=50"), "Only own private playlists are writable");
var track = new { id, name = "Song", artists = new[] { new { name = "A" } }, album = new { name = "Album" }, duration_ms = 123000, is_playable = true };
var entries = new object?[] { null, new { item = track, added_at = "2026-07-14T12:00:00Z" }, new { track },
    new { item = (object?)null }, new { item = track with { is_playable = false } }, new { item = new { type = "episode" } } };
transport.Reply(JsonSerializer.Serialize(new { items = entries, next = "next", total = 19 }));
var page = await player.PlaylistTracks(listId, 2, ct);
Check(page is { Next: 8, Skipped: 4 } && page.Items.Length == 2 && page.Items[0].AddedAt?.Day == 14
      && page.Items[1].Album == "Album" && transport.Url!.Contains($"/playlists/{listId}/items?"), "Playlist items, legacy tracks, unavailable songs and added dates");
transport.Reply("", 403);
await Reject(() => player.PlaylistTracks(listId, 0, ct), "Inaccessible playlist handled");
await Reject(() => player.CreatePlaylist("  ", ct), "Blank playlist rejected");
transport.Reply(JsonSerializer.Serialize(privateList), 201);
var created = await player.CreatePlaylist("  Night  ", ct);
Check(created.Editable && transport.Method == HttpMethod.Post && transport.Url!.EndsWith("/me/playlists")
      && transport.Body == """{"name":"Night","public":false}""", "Create a private Spotify playlist");
foreach (var denied in new[] { otherList, publicList })
{
    transport.Reply(JsonSerializer.Serialize(denied));
    await Reject(() => player.AddTrack(listId, id, ct), "Verify playlist visibility and owner before writing");
}
transport.Reply(JsonSerializer.Serialize(privateList));
transport.Reply("""{"snapshot_id":"new-snapshot"}""", 201);
await player.AddTrack(listId, id, ct);
Check(transport.Method == HttpMethod.Post && transport.Url!.EndsWith($"/playlists/{listId}/items")
      && transport.Body == "{\"uris\":[\"spotify:track:" + id + "\"]}", "Add one song to the selected private playlist");

transport.Reply("", 429);
await Reject(() => player.Current(ct), "Rate limit surfaced");
await Reject(() => player.Current(ct), "Rate-limit cooldown blocks additional calls");
await auth.Logout();
Check(!player.Available && !auth.CanReadPlaylists && !auth.CanEditPrivate, "Disconnect revokes local access");

// Two independent guest transports on loopback, no Wi-Fi adapter required.
var loop = new Link("loop", "127.0.0.1", "255.0.0.0");
var local = new Fake();
using var main = new Conductor(local, 0);
main.Room.Start(loop);
int port = main.Room.Port;
var code = main.Room.View().Code!;
// A synthetic /32 aims the discovery probe at loopback on machines with no Wi-Fi.
var offers = await Room.Find(loop with { Mask = "255.255.255.255" }, ct, port);
Check(offers.Length == 1 && offers[0].Ip == loop.Ip, "Discovery query and host offer on loopback");
Check(main.Room.View().Peers.Length == 0 && !offers[0].Name.Contains(code), "Discovery neither joins nor reveals the invite");
var laptop = new Fake();
var third = new Fake();
using var one = new Conductor(laptop, port);
using var two = new Conductor(third, port);
using var stranger = new Conductor(new Fake(), port);
stranger.Room.Start(loop, loop.Ip, Wire.Invite());
await Task.Delay(180);
Check(main.Room.View().Peers.Length == 0, "Unpaired laptop cannot join");
await Reject(() => Task.Run(() => one.Room.Start(loop, "192.168.1.1", code)), "Reject off-subnet host");
one.Room.Start(loop, loop.Ip, code);
two.Room.Start(loop, loop.Ip, code.ToLowerInvariant());
await Wait(() => main.Room.View().Peers.Length == 2, "Guests discovered via direct room address");
await Reject(() => Task.Run(() => main.Command("play", id, 0)), "Wait for initial clock estimates");
await Wait(() => main.Room.View().Ready && one.Room.View().Ready && two.Room.View().Ready, "Both guests have clock lock");
await Reject(() => Task.Run(() => one.Command("play", id, 0)), "Guests cannot send room commands");
var due = main.Command("play", id, 0);
Check(local.History.IsEmpty && laptop.History.IsEmpty, "Commands hold for countdown");
await Wait(() => !local.History.IsEmpty && !laptop.History.IsEmpty && !third.History.IsEmpty, "All three players received the scheduled track");
var elapsed = local.History.First().Time;
Console.WriteLine($"Loopback dispatch relative to host target (microseconds) {elapsed - due}, {laptop.History.First().Time - due}, {third.History.First().Time - due}");
Check(elapsed >= due && laptop.History.Single().Command.Id == id && third.History.Single().Command.Id == id, "Same track and no early host command");
await Task.Delay(300);
Check(laptop.History.Count == 1 && third.History.Count == 1, "No duplicate starts");
two.Room.Dispose();
await Wait(() => main.Room.View().Peers.Length == 1, "Leave updates guest list");
main.Command("play", id, 0);
one.Room.Dispose();
main.Room.Dispose();
await Task.Delay(650);
Check(local.History.Count == 1 && laptop.History.Count == 1, "Leaving cancels pending playback");
await PlaybackTests.Run(Check, (ready, label) => Wait(ready, label, 7500));
Console.WriteLine($"All {checks} checks passed.");

sealed class Fake : IPlayer
{
    public bool Available => true;
    public readonly ConcurrentQueue<(Cue Command, long Time)> History = new();
    public Task<Playing?> Current(CancellationToken token) => Task.FromResult<Playing?>(null);
    public Task Apply(Cue cue, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        History.Enqueue((cue, Time.Now));
        return Task.CompletedTask;
    }
}
sealed class Stub : HttpMessageHandler
{
    readonly Queue<(int Code, string Body)> responses = new();
    public HttpMethod? Method;
    public string? Url, Body, Bearer;
    public void Reply(string body, int code = 200) => responses.Enqueue((code, body));
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
    {
        (int code, string body) = responses.Dequeue();
        Method = req.Method;
        Url = req.RequestUri!.AbsoluteUri; Bearer = req.Headers.Authorization?.Parameter;
        Body = req.Content == null ? null : await req.Content.ReadAsStringAsync(token);
        return new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(body) };
    }
}
