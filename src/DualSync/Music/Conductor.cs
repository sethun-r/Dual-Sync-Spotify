using DualSync.Network;

namespace DualSync.Music;

// Playback happens entirely inside each user's own Spotify desktop player.
sealed class Conductor : IDisposable
{
    readonly IPlayer player;
    readonly SemaphoreSlim transport = new(1, 1);
    readonly CancellationTokenSource stop = new();
    // Room callbacks, command changes and poll results use the same lock. Never
    // hold it across a Spotify request. A newer command supersedes older reads.
    readonly object gate = new();
    sealed record Probe(Cue Sent, long Issued, long Replied);
    Probe? probe;
    (Cue Command, long Due, CancellationToken Token)? deferred;
    public PlaybackTiming Timing { get; } = new();
    public Room Room { get; }
    public volatile Playing? Current;
    public volatile string? Problem;
    public volatile bool AutoSync = true;
    long revision, lastChange, nextPoll, lastFix, confirmedStart, scheduled;
    public int PendingMs => (int)Math.Max(0, (Interlocked.Read(ref scheduled) - Time.Now) / 1000);

    public Conductor(IPlayer player, int port = 47930)
    {
        this.player = player;
        Room = new(() => player.Available, Schedule, port, () => Timing.Profile, gate);
    }

    public void Leave()
    {
        lock (gate)
        {
            Room.Dispose();
            revision++;
            probe = null;
            deferred = null;
            Problem = null;
            nextPoll = scheduled = lastChange = lastFix = confirmedStart = 0;
        }
    }

    public void Reset(string? device = null, string? path = null)
    {
        lock (gate)
        {
            Leave();
            Current = null;
            Timing.Select(device, path);
        }
    }

    public async Task Watch()
    {
        var token = stop.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(300, token);
                long version;
                lock (gate)
                {
                    if (!player.Available || Time.Now < nextPoll || scheduled != 0) continue;
                    version = revision;
                }
                try
                {
                    var value = await player.Current(token);
                    lock (gate)
                    {
                        if (version != revision) continue;
                        nextPoll = Time.Now + (Room.Role == "idle" ? 12_000_000 : 5_000_000);
                        AcceptPlayback(value);
                    }
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
                catch (Exception e)
                {
                    lock (gate)
                    {
                        if (version != revision) continue;
                        Problem = Message(e);
                        probe = null;
                        deferred = null;
                        nextPoll = Time.Now + 5_000_000;
                    }
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    void AcceptPlayback(Playing? value)
    {
        bool starting = probe != null;
        if (probe is { } pending)
        {
            // Spotify may still show the old song, or the old position on a
            // replay. Do not seek anyone back to that state or learn from it.
            var sent = pending.Sent;
            bool matched = value is { Running: true } && value.Track.Id == sent.Id &&
                (sent.Action == "resume" || (value.Position > sent.Position &&
                 value.Position - sent.Position <= (value.At - pending.Issued) / 1000 + value.UncertaintyMs + 50));
            if (!matched && Time.Now - pending.Replied < 2_500_000)
            {
                nextPoll = Time.Now + 800_000;
                return;
            }
            probe = null;
            var waiting = deferred;
            deferred = null;
            Current = value;
            if (!matched) return;
            Timing.Measure(sent, pending.Issued, pending.Replied, value!);
            if (sent.Action == "play") Room.Announce();
            confirmedStart = Time.Now;
            if (waiting is { } observation && observation.Command.Id == sent.Id &&
                Time.Now - observation.Due < 4_000_000 && !observation.Token.IsCancellationRequested)
                Schedule(observation.Command, observation.Due, observation.Token);
        }
        else Current = value;

        if (value != null && Room.Role == "host" && AutoSync && (starting || Time.Now - lastChange > 3_000_000))
            Room.Dispatch(new("observe", value.Track.Id, value.AtTime(Time.Now), value.Running, value.UncertaintyMs), false);
    }

    public long Command(string action, string id, int position)
    {
        lock (gate)
        {
            if (action == "play") return Room.Dispatch(new("play", id, 0, true));
            var track = Current;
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
    }

    // Small playhead differences are actionable just after a confirmed start,
    // but not on every poll. Allow for uncertainty in both HTTP measurements.
    public static Cue? Correction(Playing? local, Cue remote, long now, bool force, bool startup = false)
    {
        if (local == null || local.Track.Id != remote.Id)
            return remote.Running ? remote with { Action = "play" } : null;
        if (local.Running != remote.Running)
            return remote with { Action = remote.Running ? "play" : "pause" };
        int threshold = force ? 1 : Math.Max(startup ? 80 : 300, local.UncertaintyMs + remote.UncertaintyMs);
        if (Math.Abs(local.AtTime(now) - remote.Position) >= threshold)
            return remote with { Action = "seek" };
        return null;
    }

    // Called under gate. A host observation can arrive before our Play request
    // returns, or before its first valid progress read. Reuse that read.
    void Schedule(Cue command, long due, CancellationToken token)
    {
        if (command.Action == "observe" && !AutoSync) return;
        if (command.Action is "observe" or "sync" && (scheduled != 0 || probe != null))
        {
            if (command.Action == "sync" || deferred?.Command.Action != "sync")
                deferred = (command, due, token);
            return;
        }
        if (command.Action != "observe")
        {
            revision++;
            scheduled = due;
            probe = null;
            deferred = null;
        }
        _ = Execute(command, due, revision, token);
    }

    static Cue Advance(Cue cue, long ms, Playing? local)
    {
        int end = local?.Track.Id == cue.Id ? Math.Max(0, local.Track.Duration - 1) : 86_400_000;
        return cue with { Position = (int)Math.Clamp(cue.Position + ms, 0, Math.Min(end, 86_400_000)) };
    }

    Cue? Resolve(Cue command, long due, long now)
    {
        var local = Current;
        int trim = Room.Role == "guest" ? Timing.Profile.TrimMs : 0;
        if (command.Action is "observe" or "sync")
        {
            bool startup = confirmedStart != 0 && now - confirmedStart < 4_000_000 &&
                local?.Track.Id == command.Id && local.Running && command.Running;
            if (command.Action == "observe" && (!AutoSync || local?.At < now - 9_000_000 ||
                (!startup && now - lastChange < 3_000_000) ||
                (local?.Track.Id == command.Id && local.Running == command.Running && lastFix != 0 && now - lastFix < 10_000_000)))
                return null;
            var target = Advance(command, trim + (command.Running ? (now - due) / 1000 : 0), local);
            var fix = Correction(local, target, now, command.Action == "sync", startup);
            if (fix == null) return null;
            lastFix = now;
            // The host keeps playing while Spotify processes a guest correction.
            if (!fix.Running) return fix;
            int reaction = fix.Action == "seek" ? Timing.SeekMs : Timing.Profile.StartMs ?? 0;
            return Advance(fix, reaction, local);
        }
        if (command.Action == "resume" && local?.Track.Id != command.Id)
            command = command with { Action = "play" };
        if (command.Action is "play" or "seek" or "resume") lastFix = 0;
        if (command.Action is not ("play" or "seek")) return command;
        // Play already includes trim in the deadline. Seek needs it in the position.
        long late = command.Running && now - due > 20_000 ? (now - due) / 1000 : 0;
        return Advance(command, late + (command.Action == "seek" ? trim : 0), local);
    }

    async Task Execute(Cue command, long due, long version, CancellationToken token)
    {
        try
        {
            await Time.Until(due, token);
            await transport.WaitAsync(token);
            try
            {
                Cue? actual;
                long issued;
                lock (gate)
                {
                    if (token.IsCancellationRequested || version != revision) return;
                    actual = Resolve(command, due, Time.Now);
                    if (actual == null) return;
                    if (command.Action == "observe")
                    {
                        version = ++revision;
                        scheduled = due;
                    }
                    confirmedStart = 0;
                    lastChange = issued = Time.Now;
                }
                await player.Apply(actual, token);
                lock (gate)
                {
                    if (token.IsCancellationRequested || version != revision) return;
                    long replied = Time.Now;
                    if (actual.Running && actual.Action is "play" or "resume" or "seek")
                        probe = new(actual, issued, replied);
                    Problem = null;
                    Room.Report(false);
                    if (Current is { } old && old.Track.Id == actual.Id)
                    {
                        int position = actual.Action switch
                        {
                            "pause" => old.AtTime(issued),
                            "resume" => old.Position,
                            _ => actual.Position
                        };
                        Current = new(old.Track, position, actual.Running, issued);
                    }
                    else Current = null;
                    // Let guests start their status reads first.
                    nextPoll = replied + (probe != null && Room.Role == "host" ? 1_100_000 : 750_000);
                }
            }
            finally { transport.Release(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception e)
        {
            lock (gate)
            {
                if (token.IsCancellationRequested || version != revision) return;
                Problem = Message(e);
                Room.Report(true);
                nextPoll = Time.Now + 3_000_000;
            }
        }
        finally
        {
            lock (gate)
            {
                if (version == revision)
                {
                    scheduled = 0;
                    if (probe == null) deferred = null;
                }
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
    public void Dispose() { stop.Cancel(); Leave(); }
}
