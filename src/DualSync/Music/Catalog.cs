using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DualSync.Music;

sealed partial class Spotify
{
    record Profile(Guid Session, string Owner, string PinKey);
    readonly SemaphoreSlim profileLock = new(1, 1);
    Profile? profile;
    static string? Field(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.String
            ? item.GetString() : null;
    static int? Number(JsonElement value, string key) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(key, out var item) && item.ValueKind == JsonValueKind.Number
            && item.TryGetInt32(out var n) ? n : null;

    // Only an opaque key reaches local browser storage. OAuth tokens stay in the app.
    async Task<Profile> Account(CancellationToken token)
    {
        await profileLock.WaitAsync(token);
        try
        {
            var session = auth.Session;
            if (profile?.Session == session && auth.Connected) return profile;
            var me = await Api("me", token);
            if (session != auth.Session || !auth.Connected || Field(me, "id") is not { Length: > 0 } owner)
                throw new InvalidOperationException("Reconnect Spotify to access your pins.");
            var stable = Field(me, "account_id") ?? owner;
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes("DualSync/Pins/" + stable));
            return profile = new Profile(session, owner, Convert.ToHexString(hash));
        }
        finally { profileLock.Release(); }
    }

    public async Task<string> PinKey(CancellationToken token) => (await Account(token)).PinKey;

    static string? Cover(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("images", out var images)
            || images.ValueKind != JsonValueKind.Array) return null;
        foreach (var image in images.EnumerateArray())
            if (Field(image, "url") is { } url && url.StartsWith("https://i.scdn.co/image/", StringComparison.Ordinal))
                return url;
        return null;
    }

    static Song? Read(JsonElement item)
    {
        if (!Song.Valid(Field(item, "id")) || !item.TryGetProperty("album", out var album)
            || album.ValueKind != JsonValueKind.Object || Field(item, "name") is not { } title
            || !item.TryGetProperty("artists", out var artists) || artists.ValueKind != JsonValueKind.Array
            || Number(item, "duration_ms") is not int duration
            || (item.TryGetProperty("is_playable", out var can) && can.ValueKind == JsonValueKind.False)
            || (item.TryGetProperty("is_local", out var local) && local.ValueKind == JsonValueKind.True)) return null;
        return new(Field(item, "id")!, title,
            string.Join(", ", artists.EnumerateArray().Select(a => Field(a, "name")).OfType<string>()),
            Cover(album), duration, Field(album, "name") ?? "");
    }

    static Song? PlaylistSong(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object ||
            !(entry.TryGetProperty("item", out var wrapped) || entry.TryGetProperty("track", out wrapped)) ||
            Read(wrapped) is not { } song) return null;
        return DateTimeOffset.TryParse(Field(entry, "added_at"), out var at) ? song with { AddedAt = at } : song;
    }

    static Playlist? ListInfo(JsonElement value, string? account = null)
    {
        if (Field(value, "id") is not { } id || !Song.Valid(id) || Field(value, "name") is not { } name) return null;
        value.TryGetProperty("owner", out var owner);
        var isPrivate = value.TryGetProperty("public", out var publicity) && publicity.ValueKind == JsonValueKind.False;
        var hasItems = value.TryGetProperty("items", out var items) || value.TryGetProperty("tracks", out items);
        return new(id, name, Field(owner, "display_name") ?? Field(owner, "id") ?? "Spotify", Cover(value),
            hasItems ? Number(items, "total") : null, isPrivate && account != null && account == Field(owner, "id"));
    }

    // Advance by the raw count, including unavailable entries, without ever following an arbitrary URL.
    static Page<T> Results<T>(JsonElement data, int offset, Func<JsonElement, T?> read, int maxOffset = 1_000_000)
        where T : class
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty("items", out var array) || array.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Spotify did not return a list. Try again or open it in Spotify.");
        var count = array.GetArrayLength();
        var items = array.EnumerateArray().Select(read).OfType<T>().ToArray();
        int? next = count > 0 && offset + count <= maxOffset && Field(data, "next") != null ? offset + count : null;
        return new(items, next, Number(data, "total"), count - items.Length);
    }

    static void Validate(string query, int offset)
    {
        if (query.Length is < 1 or > 250 || offset is < 0 or > 1000)
            throw new InvalidOperationException("Enter a song, artist, playlist or Spotify link.");
    }

    public async Task<Page<Song>> Songs(string query, int offset, CancellationToken token)
    {
        Validate(query, offset);
        if (Song.Parse(query) is { } id)
        {
            var track = Read(await Api("tracks/" + id, token));
            return track == null ? new([], null, 0) : new([track], null, 1);
        }
        var data = await Api($"search?type=track&limit=10&offset={offset}&q=" + Uri.EscapeDataString(query), token);
        return Results(data.GetProperty("tracks"), offset, Read, 1000);
    }

    public async Task<Page<Playlist>> Playlists(string query, int offset, CancellationToken token)
    {
        if (query.Length == 0)
        {
            if (!auth.CanReadPlaylists) throw new InvalidOperationException("Enable playlist access in Settings first.");
            if (offset is < 0 or > 1_000_000) throw new InvalidOperationException("Invalid playlist offset.");
            var me = await Account(token);
            var library = await Api($"me/playlists?limit=50&offset={offset}", token);
            return Results(library, offset, value => ListInfo(value, me.Owner));
        }
        Validate(query, offset);
        var link = Regex.Match(query,
            @"^(?:spotify:playlist:|https://open\.spotify\.com/(?:intl-[a-z]{2}/)?playlist/)([A-Za-z0-9]{22})(?:[?#].*)?$");
        if (link.Success)
        {
            var playlist = ListInfo(await Api("playlists/" + link.Groups[1].Value + "?fields=id,name,images,owner,public,items(total)", token));
            return playlist == null ? new([], null, 0) : new([playlist], null, 1);
        }
        var data = await Api($"search?type=playlist&limit=10&offset={offset}&q=" + Uri.EscapeDataString(query), token);
        return Results(data.GetProperty("playlists"), offset, value => ListInfo(value), 1000);
    }

    public async Task<Page<Song>> PlaylistTracks(string id, int offset, CancellationToken token)
    {
        if (!Song.Valid(id) || offset is < 0 or > 1_000_000) throw new InvalidOperationException("Invalid playlist or offset.");
        var data = await Api($"playlists/{id}/items?limit=100&offset={offset}", token);
        return Results(data, offset, PlaylistSong);
    }

    public async Task<Playlist> CreatePlaylist(string name, CancellationToken token)
    {
        name = name.Trim();
        if (!auth.CanEditPrivate) throw new InvalidOperationException("Enable playlist access in Settings first.");
        if (name.Length is < 1 or > 100 || name.Any(char.IsControl))
            throw new InvalidOperationException("Choose a playlist name between 1 and 100 characters.");
        var me = await Account(token);
        var value = await Api("me/playlists", token, HttpMethod.Post, new { name, @public = false });
        return ListInfo(value, me.Owner) ?? throw new InvalidOperationException("Refresh your Spotify playlists to check the new list.");
    }

    public async Task AddTrack(string id, string songId, CancellationToken token)
    {
        if (!auth.CanEditPrivate || !Song.Valid(id) || !Song.Valid(songId))
            throw new InvalidOperationException("Choose a song and one of your private playlists.");
        var me = await Account(token);
        var list = await Api($"playlists/{id}?fields=id,name,owner,public", token);
        if (ListInfo(list, me.Owner) is not { Editable: true } target || target.Id != id || me.Session != auth.Session)
            throw new InvalidOperationException("You can only add songs to private playlists you own.");
        await Api($"playlists/{id}/items", token, HttpMethod.Post, new { uris = new[] { "spotify:track:" + songId } });
    }
}
