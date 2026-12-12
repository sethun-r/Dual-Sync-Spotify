using System.Diagnostics;

namespace DualSync.Network;

static class Time
{
    // A local monotonic timebase. Never compare wall clocks across machines.
    public static long Now => (long)(Stopwatch.GetTimestamp() * (1000000d / Stopwatch.Frequency));
    public static async Task Until(long due, CancellationToken token)
    {
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var left = due - Now;
            if (left <= 0) return;
            if (left > 2_000) await Task.Delay((int)(left / 1000) - 1, token);
            else await Task.Yield();
        }
    }
}

// Four timestamps, adapted from the original DualSync clock synchronizer.
// Host initiates probes, so offset here means peer clock minus host clock.
sealed class Timing
{
    readonly Queue<(long at, long rtt, long offset)> samples = new();
    long lastLoss = long.MinValue / 2;
    public long Offset { get; private set; }
    public bool Locked => samples.Count >= 3;
    public int? Ping => samples.Count == 0 ? null : (int)Math.Ceiling(samples.Last().rtt / 1000.0);
    public void Missed(long now) => lastLoss = now;

    public bool Add(long t1, long t2, long t3, long t4)
    {
        var rtt = t4 - t1 - (t3 - t2);
        if (t1 < 0 || t2 < 0 || t3 < t2 || t4 < t1 || rtt < 0 || t4 - t1 > 2_000_000
            || t3 > long.MaxValue / 4) return false;
        var offset = ((t2 - t1) + (t3 - t4)) / 2;
        while (samples.Count > 0 && t4 - samples.Peek().at > 6_000_000) samples.Dequeue();
        samples.Enqueue((t4, rtt, offset));
        while (samples.Count > 10) samples.Dequeue();
        var best = samples.OrderBy(s => s.rtt).Take(4).Select(s => s.offset).Order().ToArray();
        Offset = (best[(best.Length - 1) / 2] + best[best.Length / 2]) / 2;
        return true;
    }

    public bool Fast(long now)
    {
        if (!Locked || now - lastLoss < 4_000_000 || now - samples.Last().at > 1_600_000) return false;
        var recent = samples.TakeLast(5).Select(x => x.rtt).ToArray();
        return recent.Max() <= 30_000 && recent.Max() - recent.Min() <= 15_000;
    }

    public static int Countdown(IEnumerable<Timing> links, long now) => links.All(t => t.Fast(now)) ? 100 : 500;
}
