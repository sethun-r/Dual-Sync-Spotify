using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace DualSync.Music;

// This is the only calibration data sent to the room. Positive trim means that
// the guest sounds late even when Spotify reports matching playheads.
record StartProfile(int? StartMs = null, int TrimMs = 0)
{
    public const int MaxStart = 750, MaxTrim = 300;

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => (StartMs is null or >= 0 and <= MaxStart) && TrimMs is >= -MaxTrim and <= MaxTrim;

    public int AdvanceFrom(StartProfile host)
    {
        if (!Valid || !host.Valid) return 0;
        int gap = (StartMs - host.StartMs) ?? 0;
        // Keep every deadline inside the room's 1.5 s acceptance window, even
        // with a 500 ms countdown and two guests at opposite extremes.
        return Math.Clamp(gap + TrimMs, -450, 450);
    }
}

sealed class PlaybackTiming
{
    record Saved(string Device, DateTimeOffset Updated, int[] Starts, int TrimMs);
    readonly object gate = new();
    readonly Queue<int> starts = new();
    volatile StartProfile profile = new();
    string? file;
    string device = "";
    DateTimeOffset updated;
    int? seekMs;
    int fallbackMs;

    public StartProfile Profile => profile;
    public int SeekMs { get { lock (gate) return seekMs ?? fallbackMs; } }

    public void Select(string? player = null, string? path = null)
    {
        lock (gate)
        {
            starts.Clear();
            seekMs = null;
            fallbackMs = 0;
            profile = new();
            updated = default;
            file = player == null ? null : path;
            if (player == null || file == null) return;
            device = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(player)));
            try
            {
                if (!File.Exists(file)) return;
                var saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(file));
                if (saved == null || saved.Device != device) return;
                updated = saved.Updated;
                var age = DateTimeOffset.UtcNow - updated;
                if (age >= TimeSpan.Zero && age < TimeSpan.FromDays(1) && saved.Starts != null)
                    foreach (int ms in saved.Starts.TakeLast(5))
                        if (ms is >= 0 and <= StartProfile.MaxStart) starts.Enqueue(ms);
                profile = new(Median(), Math.Clamp(saved.TrimMs, -StartProfile.MaxTrim, StartProfile.MaxTrim));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        }
    }

    public bool SetTrim(int ms)
    {
        if (Math.Abs((long)ms) > StartProfile.MaxTrim)
            throw new InvalidOperationException("Use a guest adjustment between −300 and +300 ms.");
        lock (gate)
        {
            profile = profile with { TrimMs = ms };
            return Save();
        }
    }

    // Estimate reaction time from the first confirmed playhead, including
    // Spotify's buffering. An HTTP acknowledgement alone cannot measure this.
    public void Measure(Cue sent, long issuedAt, long repliedAt, Playing sample)
    {
        if (!sent.Running || !sample.Running || sample.Track.Id != sent.Id ||
            sent.Action is not ("play" or "seek") || sample.UncertaintyMs > 200 ||
            sample.Position <= sent.Position || sample.Position >= sample.Track.Duration ||
            repliedAt < issuedAt || sample.At < repliedAt || sample.At - issuedAt > 4_000_000) return;
        long delay = (sample.At - issuedAt) / 1000 - (sample.Position - sent.Position);
        if (delay is < 0 or > StartProfile.MaxStart) return;
        lock (gate)
        {
            // A slow Play reply may include buffering. It is a poor proxy
            // for a seek, so only use short round trips until a seek is measured.
            if (repliedAt - issuedAt <= 300_000)
                fallbackMs = (int)((repliedAt - issuedAt) / 2000);
            if (sent.Action == "seek")
            {
                if (delay <= 350) seekMs = seekMs is int old ? (old + (int)delay) / 2 : (int)delay;
                return;
            }
            starts.Enqueue((int)delay);
            if (starts.Count > 5) starts.Dequeue();
            updated = DateTimeOffset.UtcNow;
            profile = profile with { StartMs = Median() };
            Save();
        }
    }

    int? Median()
    {
        if (starts.Count == 0) return null;
        var sorted = starts.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }

    bool Save()
    {
        if (file == null) return false;
        try
        {
            var value = new Saved(device, updated, starts.ToArray(), profile.TrimMs);
            File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(value));
            File.Move(file + ".tmp", file, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
