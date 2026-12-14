using System.Collections.Concurrent;
using System.Text.Json.Nodes;
using DualSync.Music;
using DualSync.Network;

static class PlaybackTests
{
    const string Id = "abcdef0123456789abcdAB";
    const string Next = "abcdef0123456789abcdAC";
    static readonly Song Track = new(Id, "Test", "Player", null, 180_000);

    public static async Task Run(Action<bool, string> check, Func<Func<bool>, string, Task> wait)
    {
        const long now = 10_000_000;
        var local = new Playing(Track, 1000, true, now);
        var observed = new Cue("observe", Id, 1180, true);
        check(Conductor.Correction(local, observed, now, false, true)?.Action == "seek" &&
            Conductor.Correction(local, observed with { Position = 820 }, now, false, true)?.Action == "seek",
            "A 180 ms startup gap is actionable in either direction");
        check(Conductor.Correction(local, observed, now, false) == null &&
            Conductor.Correction(local, observed with { Position = 1079 }, now, false, true) == null,
            "Ignore tiny startup differences and avoid chasing small changes mid-song");
        check(Conductor.Correction(local with { UncertaintyMs = 100 }, observed with { UncertaintyMs = 90 }, now, false, true) == null &&
            Conductor.Correction(local, observed with { UncertaintyMs = 250 }, now, true)?.Action == "seek",
            "Uncertain progress reads suppress automatic seeks but allow Resync");
        check(!(observed with { UncertaintyMs = -1 }).Valid && !(observed with { UncertaintyMs = int.MaxValue }).Valid,
            "Reject invalid playback uncertainty");
        check(new StartProfile(260).AdvanceFrom(new(80)) == 180 &&
            new StartProfile(80).AdvanceFrom(new(260)) == -180 &&
            new StartProfile(null, 90).AdvanceFrom(new(260)) == 90 &&
            new StartProfile(260).AdvanceFrom(new()) == 0, "Learned startup offsets and manual timing without calibration");
        check(new StartProfile(750, 300).AdvanceFrom(new(0)) == 450 &&
            new StartProfile(0, -300).AdvanceFrom(new(750)) == -450 &&
            !new StartProfile(int.MaxValue, int.MinValue).Valid, "Bound mixed guest deadlines and reject invalid profiles");

        var timing = new PlaybackTiming();
        var play = new Cue("play", Id, 120, true);
        void Measure(int ms, int uncertainty = 0) => timing.Measure(play, now, now + 80_000,
            local with { At = now + 1_000_000, Position = 1120 - ms, UncertaintyMs = uncertainty });
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            const string device = "selected-device";
            timing.Select(device, file);
            Measure(180, 201);
            Measure(-15);
            Measure(900);
            timing.Measure(play, now, now + 80_000, local with { At = now + 1_000_000, Track = Track with { Id = Next } });
            check(timing.Profile.StartMs == null, "Reject noisy, impossible, delayed and wrong-song measurements");
            foreach (int ms in new[] { 550, 170, 180, 175, 700, 185 }) Measure(ms);
            check(timing.Profile.StartMs == 180 && timing.SeekMs == 40,
                "Use the median of five recent starts and half the initial response for seeks");
            timing.Measure(play with { Action = "seek" }, now, now + 80_000, local with { At = now + 940_000 });
            check(timing.SeekMs == 60 && timing.Profile.StartMs == 180, "Learn seek latency independently of Play");
            bool rejected = false;
            try { timing.SetTrim(int.MinValue); } catch (InvalidOperationException) { rejected = true; }
            check(rejected, "Reject out-of-range guest timing");
            check(timing.SetTrim(-40), "Report a successful timing save");
            var saved = File.ReadAllText(file);
            check(!saved.Contains(device) && !saved.Contains(Id), "Timing storage omits raw device and track IDs");
            timing.Select("different-device", file);
            check(timing.Profile == new StartProfile(), "Do not reuse another player's calibration");
            timing.Select(device, file);
            check(timing.Profile == new StartProfile(180, -40), "Restore this player's offset and recent startup history");
            var stale = JsonNode.Parse(saved)!;
            stale["Updated"] = DateTimeOffset.UtcNow.AddDays(-2);
            File.WriteAllText(file, stale.ToJsonString());
            timing.Select(device, file);
            check(timing.Profile == new StartProfile(null, -40), "Expire old samples without losing manual timing");
            File.WriteAllText(file, "broken");
            timing.Select(device, file);
            check(timing.Profile == new StartProfile(), "Ignore an unreadable calibration");
        }
        finally
        {
            File.Delete(file);
            File.Delete(file + ".tmp");
        }

        // The host starts in between two guests. One returns the old song on
        // its first poll, the other is still awaiting Play when the host reports.
        var loop = new Link("loop", "127.0.0.1", "255.0.0.0");
        var desktop = new Simulated(240);
        var fast = new Simulated(60) { Stale = true };
        var slow = new Simulated(420) { FirstReplyMs = 1850 };
        using var host = new Conductor(desktop, 0);
        host.Room.Start(loop);
        using var earlier = new Conductor(fast, host.Room.Port);
        using var later = new Conductor(slow, host.Room.Port);
        earlier.Room.Start(loop, loop.Ip, host.Room.View().Code);
        later.Room.Start(loop, loop.Ip, host.Room.View().Code);
        await wait(() => host.Room.View().Peers.Length == 2 && host.Room.View().Ready &&
            earlier.Room.View().Ready && later.Room.View().Ready, "Playback simulation has two clock-locked guests");
        var watchers = new[] { host.Watch(), earlier.Watch(), later.Watch() };
        host.Command("play", Id, 0);
        await wait(() => fast.Seeks == 1 && slow.Seeks == 1, "Correct both guests despite a stale read and a late Play reply");
        await Task.Delay(200);
        long when = Time.Now;
        int fastGap = fast.Position(when) - desktop.Position(when);
        int slowGap = slow.Position(when) - desktop.Position(when);
        Console.WriteLine($"Simulated first-song gaps after correction (ms) {fastGap}, {slowGap}");
        check(Math.Abs(fastGap) < 75 && Math.Abs(slowGap) < 75 && desktop.Seeks == 0,
            "Only guests seek and both finish below the startup threshold");
        await wait(() => host.Room.View().Peers.Any(p => p.AdvanceMs is >= 175 and <= 185) &&
            host.Room.View().Peers.Any(p => p.AdvanceMs is >= -185 and <= -175),
            "Host receives both independent startup estimates");
        host.Command("play", Next, 0);
        await wait(() => fast.Starts.Count == 2 && slow.Starts.Count == 2 && desktop.Starts.Count == 2,
            "All devices receive the next song");
        var starts = new[] { fast.Starts.Last(), slow.Starts.Last(), desktop.Starts.Last() };
        Console.WriteLine($"Simulated next-song start spread (ms) {(starts.Max() - starts.Min()) / 1000.0:F1}");
        check(starts.Max() - starts.Min() < 75_000, "Stagger requests in both directions to align the next song");
        await wait(() => host.Current?.Track.Id == Next && earlier.Current?.Track.Id == Next && later.Current?.Track.Id == Next,
            "Confirm all three new playheads");
        await Task.Delay(650);
        check(fast.Seeks == 1 && slow.Seeks == 1 && host.Problem == null && earlier.Problem == null && later.Problem == null,
            "No redundant corrections on an aligned start");
        check(!earlier.Timing.SetTrim(125), "Session-only timing is reported if storage is unavailable");
        later.Timing.SetTrim(-110);
        host.Command("sync", Next, 0);
        await wait(() => fast.Seeks == 2 && slow.Seeks == 2, "Explicit Resync applies both manual offsets");
        await Task.Delay(150);
        when = Time.Now;
        check(Math.Abs(fast.Position(when) - desktop.Position(when) - 125) < 55 &&
            Math.Abs(slow.Position(when) - desktop.Position(when) + 110) < 55,
            "Positive trim advances a late speaker and negative trim delays an early one");
        host.Command("seek", Next, 40_000);
        await wait(() => fast.Seeks == 3 && slow.Seeks == 3 && desktop.Seeks == 1, "Host seek reaches both guests");
        await Task.Delay(250);
        when = Time.Now;
        check(Math.Abs(fast.Position(when) - desktop.Position(when) - 125) < 55 &&
            Math.Abs(slow.Position(when) - desktop.Position(when) + 110) < 55,
            "Seeking keeps each speaker adjustment");
        host.Command("pause", Next, 0);
        await wait(() => host.Current?.Running == false && earlier.Current?.Running == false && later.Current?.Running == false,
            "Pause supersedes pending seeks");
        earlier.AutoSync = false;
        fast.ResumeDelay = slow.ResumeDelay = 210;
        host.Command("resume", Next, 0);
        await wait(() => slow.Seeks == 4, "A guest that resumes late is corrected");
        await Task.Delay(350);
        check(fast.Seeks == 3 && earlier.Current?.Running == true && earlier.Timing.Profile.StartMs is >= 58 and <= 62,
            "Turning off drift correction preserves explicit playback and resume does not change calibration");
        // A guest with a later deadline must not start once the host closes.
        earlier.Timing.SetTrim(-300);
        earlier.Room.Announce();
        await wait(() => host.Room.View().Peers.Any(p => p.AdvanceMs == -450), "Updated guest timing reaches the host");
        host.Command("play", Id, 0);
        host.Leave();
        await wait(() => earlier.Room.View().Ended, "Host closure reaches the delayed guest");
        await Task.Delay(1100);
        check(fast.Starts.Count == 2 && desktop.Starts.Count == 2, "Ending a room cancels staggered playback");
        host.Dispose();
        earlier.Dispose();
        later.Dispose();
        await Task.WhenAll(watchers);
    }

    sealed class Simulated(int latency) : IPlayer
    {
        public bool Available => true;
        public readonly ConcurrentQueue<long> Starts = new();
        public int FirstReplyMs = 60;
        public int ResumeDelay = 30;
        public bool Stale;
        public int Seeks;
        volatile Playing? current;
        public int Position(long at) => current!.AtTime(at);

        public Task<Playing?> Current(CancellationToken token)
        {
            var value = current;
            if (value == null) return Task.FromResult<Playing?>(null);
            long now = Time.Now;
            if (Stale)
            {
                Stale = false;
                return Task.FromResult<Playing?>(new(Track with { Id = Next }, 45000, true, now));
            }
            return Task.FromResult<Playing?>(value with { At = now, Position = value.AtTime(now) });
        }

        public async Task Apply(Cue cue, CancellationToken token)
        {
            long start = Time.Now + (cue.Action switch { "play" => latency, "resume" => ResumeDelay, _ => 30 }) * 1000L;
            int position = cue.Action is "pause" or "resume" ? Position(start) : cue.Position;
            current = new(Track with { Id = cue.Id }, position, cue.Running, start);
            if (cue.Action == "play") Starts.Enqueue(start);
            else if (cue.Action == "seek") Interlocked.Increment(ref Seeks);
            await Task.Delay(cue.Action == "play" && Starts.Count == 1 ? FirstReplyMs : 60, token);
        }
    }
}
