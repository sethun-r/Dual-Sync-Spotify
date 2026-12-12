using DualSync.Network;

namespace DualSync.Music;

// Playback happens entirely inside each user's own Spotify desktop player.
sealed class Conductor : IDisposable
{
    readonly IPlayer player;
    readonly SemaphoreSlim transport = new(1, 1);
    readonly SemaphoreSlim polling = new(1, 1);
    readonly CancellationTokenSource stop = new();
    public Room Room { get; }
    public volatile Playing? Current;
    public volatile string? Problem;
    public volatile bool AutoSync = true;
    long revision, lastChange, nextPoll, lastFix;
    public int PendingMs => (int)Math.Max(0, (Interlocked.Read(ref scheduled) - Time.Now) / 1000);
    long scheduled;

    public Conductor(IPlayer player, int port = 47930)
    {
        this.player = player;
        Room = new(() => player.Available, Schedule, port);
    }

    public void Reset()
    {
        Room.Dispose();
        Interlocked.Increment(ref revision);
        Current = null;
        Problem = null;
        nextPoll = scheduled = lastChange = lastFix = 0;
    }
    public async Task Watch()
    {
        var token = stop.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(300, token);
                if (!player.Available || Time.Now < Interlocked.Read(ref nextPoll) || PendingMs > 0) continue;
                await Refresh(token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
    async Task Refresh(CancellationToken token)
    {
        if (!await polling.WaitAsync(0, token)) return;
        var v = Interlocked.Read(ref revision);
        try
        {
            var value = await player.Current(token);
            if (v != Interlocked.Read(ref revision)) return;
            Current = value;
            if (value != null && Room.Role == "host" && AutoSync && Time.Now - lastChange > 3_000_000)
            {
                // Also reconcile a track changed in the host's Spotify app. That app
                // started before we could observe it, so only guests catch up here.
                Room.Dispatch(new("observe", value.Track.Id, value.AtTime(Time.Now), value.Running), false);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e) { if (v == revision) Problem = Message(e); }
        finally
        {
            if (v == revision) Interlocked.Exchange(ref nextPoll, Time.Now + (Room.Role == "idle" ? 12_000_000 : 5_000_000));
            polling.Release();
        }
    }
    public long Command(string action, string id, int position)
    {
        var track = Current;
        if (action == "play") return Room.Dispatch(new("play", id, 0, true));
        if (track == null || track.Track.Id != id) throw new InvalidOperationException("Select a track first.");
        var pos = track.AtTime(Time.Now);
        return action switch
        {
            "pause" => Room.Dispatch(new("pause", id, pos, false)),
            "resume" => Room.Dispatch(new("resume", id, pos, true)),
            "seek" => Room.Dispatch(new("seek", id, Math.Clamp(position, 0, Math.Max(0, track.Track.Duration - 1)), track.Running)),
            "sync" => Room.Dispatch(new("sync", id, pos, track.Running), false),
            _ => throw new InvalidOperationException("Unknown playback command.")
        };
    }

    // Player progress is an estimate, not an acoustic measurement. Avoid repeated
    // seeks for small offsets or for a player that is still starting up.
    public static Cue? Correction(Playing? local, Cue remote, long now, bool force)
    {
        if (local == null || local.Track.Id != remote.Id)
            return remote.Running ? remote with { Action = "play" } : null;
        if (local.Running != remote.Running)
            return remote with { Action = remote.Running ? "play" : "pause" };
        if (Math.Abs(local.AtTime(now) - remote.Position) >= (force ? 1 : 300))
            return remote with { Action = "seek" };
        return null;
    }

    void Schedule(Cue command, long due, CancellationToken token)
    {
        if (command.Action == "observe" && (!AutoSync || Time.Now - lastChange < 3_000_000)) return;
        var version = Interlocked.Increment(ref revision);
        if (command.Action != "observe") Interlocked.Exchange(ref scheduled, due);
        _ = Execute(command, due, version, token);
    }
    async Task Execute(Cue command, long due, long version, CancellationToken token)
    {
        try
        {
            await Time.Until(due, token);
            await transport.WaitAsync(token);
            try
            {
                if (version != Interlocked.Read(ref revision)) return;
                var now = Time.Now;
                Cue? actual = command;
                if (command.Action is "observe" or "sync")
                {
                    if (command.Action == "observe" && (Current?.At < now - 9_000_000 ||
                        (Current?.Track.Id == command.Id && Current.Running == command.Running && now - lastFix < 10_000_000))) return;
                    actual = Correction(Current, command, now, command.Action == "sync");
                    if (actual == null) return;
                    lastFix = now;
                }
                if (actual.Action == "resume" && Current?.Track.Id != command.Id)
                    actual = actual with { Action = "play" };
                if (actual.Running && actual.Action is "play" or "seek" && now - due > 20_000)
                    actual = actual with { Position = Math.Min(86_400_000, actual.Position + (int)((now - due) / 1000)) };
                lastChange = now;
                await player.Apply(actual, token);
                if (token.IsCancellationRequested || version != revision) return;
                Problem = null;
                Room.Report(false);
                if (Current is { } old && old.Track.Id == actual.Id)
                    Current = new(old.Track, actual.Action == "pause" ? old.AtTime(now) : actual.Position, actual.Running, now);
                else Current = null;
                Interlocked.Exchange(ref nextPoll, Time.Now + 750_000);
            }
            finally { transport.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            if (!token.IsCancellationRequested)
            {
                Problem = Message(e);
                Room.Report(true);
                Interlocked.Exchange(ref nextPoll, Time.Now + 3_000_000);
            }
        }
    }

    public static string Message(Exception error) => error switch
    {
        InvalidOperationException => error.Message,
        System.Net.Sockets.SocketException => "Wi-Fi unavailable or room port in use. Check your network.",
        HttpRequestException or OperationCanceledException => "Spotify did not respond. Check your internet connection.",
        _ => "That action failed. Check your Spotify player and try again."
    };
    public void Dispose() { stop.Cancel(); Room.Dispose(); }
}
