using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace DualSync.Music;

sealed class Authorization(HttpClient http, string callback, string? folder = null)
{
    record Pending(string Client, string State, string Verifier, DateTimeOffset Until);
    record Saved(string Client, string Refresh, string Scopes = "");
    const string PlaybackScopes = "user-read-playback-state user-modify-playback-state";
    const string PlaylistScopes = "playlist-read-private playlist-read-collaborative playlist-modify-private";
    string scopes = "";
    public bool CanReadPlaylists => Connected && scopes.Split(' ').Contains("playlist-read-private");
    public bool CanEditPrivate => Connected && scopes.Split(' ').Contains("playlist-modify-private");
    public Guid Session { get; private set; } = Guid.NewGuid();
    readonly SemaphoreSlim gate = new(1, 1);
    readonly object sync = new();
    Pending? pending;
    string? access, refresh;
    DateTimeOffset expires;
    public string ClientId { get; private set; } = "";
    public bool Connected => access != null || refresh != null;
    public string Callback => callback;
    public string? Warning { get; private set; }
    string PathName => Path.Combine(folder!, "spotify.dat");
    IDataProtector? protector;

    public void Restore()
    {
        if (folder == null || !OperatingSystem.IsWindows()) return;
        try
        {
            Directory.CreateDirectory(folder);
            protector = DataProtectionProvider.Create(new DirectoryInfo(Path.Combine(folder, "keys")),
                b => { if (OperatingSystem.IsWindows()) b.ProtectKeysWithDpapi(); }).CreateProtector("DualSync.Spotify.v1");
            if (!File.Exists(PathName)) return;
            var saved = JsonSerializer.Deserialize<Saved>(protector.Unprotect(File.ReadAllText(PathName)))!;
            ClientId = saved.Client;
            refresh = saved.Refresh;
            scopes = saved.Scopes ?? "";
        }
        catch (Exception) { Warning = "Could not restore sign-in. Connect Spotify again."; }
    }
    void Save()
    {
        if (protector == null || refresh == null) return;
        try
        {
            var value = protector.Protect(JsonSerializer.Serialize(new Saved(ClientId, refresh, scopes)));
            File.WriteAllText(PathName + ".tmp", value);
            File.Move(PathName + ".tmp", PathName, true);
        }
        catch (Exception) { Warning = "Could not save sign-in. You may need to reconnect next time."; }
    }
    public async Task Logout()
    {
        await gate.WaitAsync();
        try
        {
            lock (sync) pending = null;
            access = refresh = null;
            scopes = "";
            Session = Guid.NewGuid();
            expires = default;
            Warning = null;
            if (folder != null && OperatingSystem.IsWindows())
            {
                File.Delete(PathName);
                File.Delete(PathName + ".tmp");
            }
        }
        finally { gate.Release(); }
    }

    static string RandomText() => WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(48));
    public string Begin(string client, bool playlists = false)
    {
        if (!Regex.IsMatch(client, @"\A[0-9a-fA-F]{32}\z"))
            throw new InvalidOperationException("Enter the 32-character Client ID from your Spotify developer app.");
        var p = new Pending(client, RandomText(), RandomText(), DateTimeOffset.UtcNow.AddMinutes(10));
        lock (sync) pending = p;
        string challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(p.Verifier)));
        return QueryHelpers.AddQueryString("https://accounts.spotify.com/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = client,
            ["response_type"] = "code",
            ["redirect_uri"] = callback,
            ["state"] = p.State,
            ["code_challenge_method"] = "S256",
            ["code_challenge"] = challenge,
            ["scope"] = playlists ? PlaybackScopes + " " + PlaylistScopes : PlaybackScopes,
            ["show_dialog"] = "true"
        });
    }

    public async Task Complete(string state, string code)
    {
        await gate.WaitAsync();
        try
        {
            Pending p;
            lock (sync)
            {
                if (pending == null || state != pending.State || pending.Until < DateTimeOffset.UtcNow)
                    throw new InvalidOperationException("Sign-in expired. Start again in Dual Sync.");
                p = pending;
                pending = null;
            }
            if (string.IsNullOrEmpty(code)) throw new InvalidOperationException("Spotify sign-in was cancelled.");
            await Exchange(new()
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["redirect_uri"] = callback,
                ["client_id"] = p.Client,
                ["code_verifier"] = p.Verifier
            }, CancellationToken.None);
        }
        finally { gate.Release(); }
    }

    public async Task<string> Token(CancellationToken token, string? rejected = null)
    {
        await gate.WaitAsync(token);
        try
        {
            if (access != null && access != rejected && expires > DateTimeOffset.UtcNow.AddSeconds(60)) return access;
            if (refresh == null) throw new InvalidOperationException("Connect Spotify in Settings first.");
            await Exchange(new()
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh,
                ["client_id"] = ClientId
            }, token);
            return access!;
        }
        finally { gate.Release(); }
    }

    async Task Exchange(Dictionary<string, string> form, CancellationToken token)
    {
        using var data = new FormUrlEncodedContent(form);
        using var result = await http.PostAsync("https://accounts.spotify.com/api/token", data, token);
        if (!result.IsSuccessStatusCode)
        {
            if (result.StatusCode == System.Net.HttpStatusCode.BadRequest && form["grant_type"] == "refresh_token")
            {
                refresh = access = null;
                if (protector != null) File.Delete(PathName);
            }
            throw new InvalidOperationException("Spotify sign-in failed. Check your Client ID and redirect URI, then reconnect.");
        }
        using var doc = JsonDocument.Parse(await result.Content.ReadAsByteArrayAsync(token));
        var root = doc.RootElement;
        if (form["grant_type"] == "authorization_code")
        {
            scopes = "";
            Session = Guid.NewGuid();
        }
        if (root.TryGetProperty("scope", out var granted)) scopes = granted.GetString() ?? "";
        access = root.GetProperty("access_token").GetString();
        if (root.TryGetProperty("refresh_token", out var next)) refresh = next.GetString();
        else if (form["grant_type"] != "refresh_token") refresh = null;
        expires = DateTimeOffset.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32());
        ClientId = form["client_id"];
        Warning = null;
        Save();
    }
}
