using System.Diagnostics;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using DualSync.Music;
using DualSync.Network;

var headless = args.Contains("--no-browser");
const string root = "http://127.0.0.1:47911";
const string callback = root + "/callback";
var desktop = OperatingSystem.IsWindows() && !headless;
using var single = new Mutex(false, "DualSync.Spotify.Personal.1", out var first);
if (desktop && !first) { Open(root); return; }

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], ContentRootPath = AppContext.BaseDirectory });
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(IPAddress.Loopback, 47911);
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = 4096;
});
var app = builder.Build();
using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
{ Timeout = TimeSpan.FromSeconds(9) };
var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DualSyncSpotify");
var timingFile = OperatingSystem.IsWindows() ? Path.Combine(dataDir, "timing.json") : null;
var auth = new DualSync.Music.Authorization(http, callback, dataDir);
auth.Restore();
var music = new Spotify(http, auth);
using var engine = new Conductor(music);
var uiKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
var lastUi = Time.Now;
var started = Time.Now;
var assets = new Dictionary<string, (byte[] bytes, string type)>();
foreach (var (file, type) in new[] { ("index.html", "text/html; charset=utf-8"), ("styles.css", "text/css"),
    ("app.js", "text/javascript"), ("library.js", "text/javascript"), ("catalog.js", "text/javascript"), ("library.css", "text/css"), ("spotify.svg", "image/svg+xml"), ("mark.svg", "image/svg+xml"), ("vinyl.svg", "image/svg+xml") })
{
    using var input = Assembly.GetExecutingAssembly().GetManifestResourceStream("DualSync.Web." + file)
        ?? throw new Exception("Missing embedded UI file: " + file);
    using var stream = new MemoryStream();
    input.CopyTo(stream);
    var bytes = stream.ToArray();
    if (file == "index.html") bytes = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace("{{KEY}}", uiKey));
    assets["/" + file] = (bytes, type);
}
app.Use(async (ctx, next) =>
{
    var req = ctx.Request;
    var headers = ctx.Response.Headers;
    headers.CacheControl = "no-store";
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Content-Type-Options"] = "nosniff";
    headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' https://i.scdn.co; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; object-src 'none'; base-uri 'none'; form-action 'self'";
    if (req.Host.Value != "127.0.0.1:47911" || (req.Path.StartsWithSegments("/api") &&
        (req.Headers["X-DualSync"] != uiKey || (req.Headers.Origin.Count > 0 && req.Headers.Origin != root))))
    {
        ctx.Response.StatusCode = 403;
        return;
    }
    try { await next(ctx); }
    catch (Exception err) when (!ctx.Response.HasStarted)
    {
        ctx.Response.StatusCode = 400;
        await ctx.Response.WriteAsJsonAsync(new { error = Conductor.Message(err) });
    }
});

foreach (var (path, asset) in assets)
    app.MapGet(path == "/index.html" ? "/" : path, () => Results.Bytes(asset.bytes, asset.type));
app.MapGet("/callback", async (HttpRequest req) =>
{
    try
    {
        await auth.Complete(req.Query["state"].ToString(), req.Query["code"].ToString());
        engine.Reset();
        music.Clear();
        await music.Refresh(CancellationToken.None);
        return Results.Redirect("/#settings");
    }
    catch (Exception e) { engine.Problem = Conductor.Message(e); return Results.Redirect("/#settings"); }
});
app.MapGet("/api/state", () =>
{
    Interlocked.Exchange(ref lastUi, Time.Now);
    var now = engine.Current;
    return Results.Json(new
    {
        signedIn = auth.Connected,
        session = auth.Session,
        readPlaylists = auth.CanReadPlaylists,
        editPlaylists = auth.CanEditPrivate,
        clientId = auth.ClientId,
        callback,
        room = engine.Room.View(),
        outputs = music.Outputs,
        selected = music.Selected,
        current = now?.Track,
        running = now?.Running ?? false,
        position = now?.AtTime(Time.Now) ?? 0,
        problem = engine.Problem ?? auth.Warning,
        autoSync = engine.AutoSync,
        timing = engine.Timing.Profile,
        pending = engine.PendingMs,
        computer = Environment.MachineName
    });
});
app.MapGet("/api/wifi", () => Link.All().Select(x => new { x.Name, x.Ip }));
app.MapPost("/api/connect", (Input i) =>
{
    if (engine.Room.Role != "idle") throw new InvalidOperationException("Leave the room before reconnecting Spotify.");
    return new { url = auth.Begin(i.Text.Trim(), i.Playlists) };
});
app.MapPost("/api/disconnect", async () =>
{
    engine.Reset(); music.Clear(); await auth.Logout();
    if (timingFile != null)
    {
        File.Delete(timingFile);
        File.Delete(timingFile + ".tmp");
    }
    return Results.Ok();
});
app.MapPost("/api/refresh", async (CancellationToken ct) => { await music.Refresh(ct); engine.Problem = null; return Results.Ok(); });
app.MapPost("/api/player", (Input i) =>
{
    if (engine.Room.Role != "idle") throw new InvalidOperationException("Leave the room before switching players.");
    music.Select(i.Text);
    engine.Reset(i.Text, timingFile);
    return Results.Ok();
});
app.MapPost("/api/trim", (Input i) =>
{
    if (!music.Available) throw new InvalidOperationException("Choose your Spotify player first.");
    bool saved = engine.Timing.SetTrim(i.Position);
    engine.Room.Announce();
    return Results.Ok(new { saved });
});
app.MapGet("/api/pin-key", async (CancellationToken ct) => new { key = await music.PinKey(ct) });
app.MapPost("/api/search", (Input i, CancellationToken ct) => music.Songs(i.Text.Trim(), i.Offset, ct));
app.MapPost("/api/playlists", (Input i, CancellationToken ct) => music.Playlists(i.Text.Trim(), i.Offset, ct));
app.MapPost("/api/playlist-tracks", (Input i, CancellationToken ct) => music.PlaylistTracks(i.Id, i.Offset, ct));
app.MapPost("/api/create-playlist", (Input i, CancellationToken ct) => music.CreatePlaylist(i.Text, ct));
app.MapPost("/api/add-track", async (Input i, CancellationToken ct) =>
{
    await music.AddTrack(i.Id, i.Text, ct);
    return Results.Ok();
});
app.MapPost("/api/find", (Input i, CancellationToken ct) => Room.Find(Wifi(i.Ip), ct));
app.MapPost("/api/room", (Input i) =>
{
    if (!music.Available) throw new InvalidOperationException("Connect Spotify and choose a computer first.");
    if (i.Text == "host") engine.Room.Start(Wifi(i.Ip));
    else if (i.Text == "guest") engine.Room.Start(Wifi(i.Ip), i.Host, i.Code);
    else throw new InvalidOperationException("Choose host or join.");
    engine.Problem = null;
    return Results.Ok();
});
app.MapPost("/api/leave", () => { engine.Leave(); return Results.Ok(); });
app.MapPost("/api/command", (Input i) => new { countdown = Math.Max(0, (engine.Command(i.Text, i.Id, i.Position) - Time.Now) / 1000) });
app.MapPost("/api/auto", (Input i) => { engine.AutoSync = i.Text == "on"; return Results.Ok(); });
app.MapPost("/api/dismiss", () => { engine.Problem = null; return Results.Ok(); });
app.MapPost("/api/quit", () => { app.Lifetime.StopApplication(); return Results.Ok(); });

await app.StartAsync();
if (auth.Connected) _ = RestorePlayers();
_ = engine.Watch();

async Task RestorePlayers()
{
    try { await music.Refresh(app.Lifetime.ApplicationStopping); }
    catch (Exception e) { engine.Problem = Conductor.Message(e); }
}

if (!headless) Open(root);
else Console.WriteLine($"Dual Sync listening on {root}");
if (desktop)
{
    // Keep the backend alive during sign-in and browser background throttling.
    _ = Task.Run(async () =>
    {
        while (!app.Lifetime.ApplicationStopping.IsCancellationRequested)
        {
            await Task.Delay(5000);
            if (Time.Now - Interlocked.Read(ref lastUi) > 180_000_000 && Time.Now - started > 180_000_000)
            { app.Lifetime.StopApplication(); return; }
        }
    });
}
await app.WaitForShutdownAsync();

static Link Wifi(string ip) => Link.All().FirstOrDefault(x => x.Ip == ip)
    ?? throw new InvalidOperationException("Connect to Wi-Fi and refresh the adapter list.");
static void Open(string url)
{
    if (OperatingSystem.IsWindows())
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var edge = Path.Combine(Environment.GetFolderPath(folder), "Microsoft", "Edge", "Application", "msedge.exe");
            if (File.Exists(edge))
            {
                try { Process.Start(new ProcessStartInfo(edge) { ArgumentList = { "--app=" + url, "--window-size=1200,820" } }); return; }
                catch { /* Fall back to the default browser. */ }
            }
        }
    }
    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
record Input(string Text = "", string Id = "", int Position = 0, string Ip = "", string Host = "", string Code = "", int Offset = 0, bool Playlists = false);
