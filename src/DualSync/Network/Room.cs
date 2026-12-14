using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using DualSync.Music;

namespace DualSync.Network;

record Seat(string Name, string Ip, int? Ping, string Status, bool Ready, int? AdvanceMs = null);
record RoomView(string Role, string? Address, string? Code, int Delay, Seat[] Peers, string? Notice, bool Ready, bool Ended = false);

sealed class Room(Func<bool> available, Action<Cue, long, CancellationToken> receive, int port,
    Func<StartProfile> profile, object gate) : IDisposable
{
    sealed class Peer
    {
        public required IPEndPoint End;
        public required string Name;
        public readonly Timing Link = new();
        public StartProfile Profile = new();
        public long Last, Probe, Answered, Hello;
        public bool Ready, Locked;
        public string? Status;
        public long Ack;
        public bool Usable(long now) => Ready && Locked && now - Last < 3_200_000;
    }

    readonly Dictionary<Guid, Peer> peers = new();
    UdpClient? socket;
    CancellationTokenSource? life;
    Link? link;
    string? code, notice;
    byte[] key = [];
    Guid member;
    IPEndPoint? host;
    long lastPing, lastSeq, sequence, started, lastProbe;
    int wait = 500;
    bool locked;
    int? ping;
    string status = "Ready";
    public string Role { get { lock (gate) return socket == null ? "idle" : host == null ? "host" : "guest"; } }
    public int Port { get { lock (gate) return ((IPEndPoint)socket!.Client.LocalEndPoint!).Port; } }
    public CancellationToken Session { get { lock (gate) return life?.Token ?? new CancellationToken(true); } }

    // Broadcast queries use the selected Wi-Fi interface only. Offers contain no account info.
    public static async Task<Offer[]> Find(Link link, CancellationToken token, int port = 47930)
    {
        using var udp = new UdpClient(new IPEndPoint(link.Address, 0)) { EnableBroadcast = true };
        var offers = new Dictionary<IPAddress, Offer>();
        using var window = CancellationTokenSource.CreateLinkedTokenSource(token);
        window.CancelAfter(1300);
        var target = new IPEndPoint(link.Broadcast, port);
        await udp.SendAsync(Wire.Discover, target, token);
        try
        {
            while (offers.Count < 32)
            {
                var data = await udp.ReceiveAsync(window.Token);
                if (!link.Contains(data.RemoteEndPoint.Address) || data.RemoteEndPoint.Port != port ||
                    data.Buffer.Length > 300 || !data.Buffer.AsSpan().StartsWith(Wire.Advertise)) continue;
                var name = Encoding.UTF8.GetString(data.Buffer.AsSpan(Wire.Advertise.Length));
                offers[data.RemoteEndPoint.Address] = new(name, data.RemoteEndPoint.Address.ToString());
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        return offers.Values.ToArray();
    }

    public void Start(Link wifi, string? address = null, string? invite = null)
    {
        lock (gate)
        {
            if (socket != null) throw new InvalidOperationException("Leave the current room first.");
            IPEndPoint? remote = null;
            if (address != null)
            {
                if (!IPAddress.TryParse(address, out var ip) || !wifi.Contains(ip) || ip.Equals(wifi.Broadcast) ||
                    ip.Equals(IPAddress.Any) || ip.GetAddressBytes()[0] >= 224)
                    throw new InvalidOperationException("Enter the host's IPv4 address on this Wi-Fi network.");
                remote = new(ip, port);
            }
            var roomCode = remote == null ? Wire.Invite() : invite ?? "";
            key = Wire.Key(roomCode);
            code = remote == null ? roomCode : null;
            link = wifi;
            host = remote;
            member = Guid.NewGuid();
            notice = null;
            status = "Ready";
            wait = 500;
            ping = null;
            lastPing = lastSeq = sequence = lastProbe = 0;
            locked = false;
            started = Time.Now;
            var udp = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                // Windows needs a wildcard receive socket to accept directed broadcasts.
                udp.Client.Bind(remote == null ? new IPEndPoint(IPAddress.Any, port) : new IPEndPoint(wifi.Address, 0));
            }
            catch { udp.Dispose(); throw; }
            socket = udp;
            life = new();
            var token = life.Token;
            _ = Listen(udp, wifi, token);
            _ = Tick(token);
        }
    }

    void Send(IPEndPoint target, Packet packet)
    {
        try { socket?.Send(Wire.Seal(key, packet), target); }
        catch (SocketException) { notice = "Wi-Fi send failed. Check your network."; }
    }

    int Delay(long now) => Timing.Countdown(peers.Values.Select(p => p.Link), now);
    static string LocalName => Environment.MachineName[..Math.Min(48, Environment.MachineName.Length)];
    public void Announce()
    {
        lock (gate)
        {
            if (host != null && life is { IsCancellationRequested: false })
                Send(host, new("hello", member, ++sequence, Name: LocalName, Ready: available(), State: status,
                    Profile: profile()));
        }
    }

    async Task Tick(CancellationToken token)
    {
        try
        {
            while (true)
            {
                lock (gate)
                {
                    if (token.IsCancellationRequested) return;
                    var now = Time.Now;
                    if (host != null)
                    {
                        Announce();
                        if (now - Math.Max(started, lastPing) > 4_000_000)
                        {
                            notice = lastPing == 0 ? "No reply yet. Check the code, Wi-Fi and firewall." : "Host disconnected. Reconnecting…";
                            locked = false;
                        }
                    }
                    else
                    {
                        foreach (var (id, p) in peers.ToArray())
                        {
                            if (now - p.Last > 16_000_000) { peers.Remove(id); notice = $"{p.Name} disconnected."; continue; }
                            if (p.Answered != p.Probe) p.Link.Missed(now);
                            p.Probe = Time.Now;
                            Send(p.End, new("ping", id, T1: p.Probe, Name: LocalName, Ready: p.Locked, Ping: p.Link.Ping, Delay: Delay(now)));
                        }
                    }
                }
                await Task.Delay(650, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }

    async Task Listen(UdpClient udp, Link wifi, CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                var data = await udp.ReceiveAsync(token);
                var now = Time.Now;
                var remote = data.RemoteEndPoint;
                if (data.Buffer.Length > 1400 || !wifi.Contains(remote.Address)) continue;
                lock (gate)
                {
                    if (token.IsCancellationRequested || (host != null && !host.Equals(remote))) continue;
                    if (host == null && data.Buffer.AsSpan().SequenceEqual(Wire.Discover))
                    {
                        udp.Send([.. Wire.Advertise, .. Encoding.UTF8.GetBytes(LocalName)], remote);
                        continue;
                    }
                    var p = Wire.Open(key, data.Buffer);
                    if (p == null || p.Member == Guid.Empty) continue;
                    if (host == null) OnHost(remote, p, now);
                    else if (p.Member == member) OnGuest(remote, p, now, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { if (!token.IsCancellationRequested) await Task.Delay(100); }
        }
    }

    void OnHost(IPEndPoint end, Packet p, long now)
    {
        if (p.Kind == "hello" && !peers.ContainsKey(p.Member) && peers.Count < 12 && p.Name is { Length: > 0 and <= 48 })
            peers[p.Member] = new() { End = end, Name = p.Name, Last = now };
        if (!peers.TryGetValue(p.Member, out var peer) || !peer.End.Equals(end)) return;
        switch (p.Kind)
        {
            case "hello" when p.Seq > peer.Hello:
                peer.Hello = p.Seq;
                peer.Last = now;
                peer.Ready = p.Ready;
                peer.Profile = p.Profile is { Valid: true } timing ? timing : new();
                peer.Status = p.State is "Playback failed" or "Late command" ? p.State : null;
                break;
            case "pong" when p.T1 == peer.Probe && p.T1 != peer.Answered:
                if (!peer.Link.Add(p.T1, p.T2, p.T3, now)) return;
                peer.Answered = p.T1;
                peer.Locked = peer.Link.Locked;
                peer.Last = now;
                break;
            case "ack" when p.Seq <= sequence: peer.Ack = Math.Max(peer.Ack, p.Seq); break;
            case "leave": notice = $"{peer.Name} left the room."; peers.Remove(p.Member); break;
        }
    }

    void OnGuest(IPEndPoint end, Packet p, long now, CancellationToken token)
    {
        switch (p.Kind)
        {
            case "ping" when p.T1 > lastProbe:
                lastProbe = p.T1;
                lastPing = now;
                locked = p.Ready;
                ping = p.Ping;
                wait = p.Delay;
                notice = null;
                Send(end, new("pong", member, T1: p.T1, T2: now, T3: Time.Now));
                break;
            case "cue" when p.Command?.Valid == true && now - lastPing < 3_200_000:
                if (p.Seq < lastSeq || p.T1 > now + 1_500_000 || p.T1 < now - 1_500_000) return;
                Send(end, new("ack", member, p.Seq));
                if (p.Seq == lastSeq) return;
                lastSeq = p.Seq;
                wait = p.Delay;
                status = now - p.T1 > 50_000 ? "Late command" : "Ready";
                if (available()) receive(p.Command, p.T1, token);
                break;
            case "bye":
                notice = "The host ended this room.";
                locked = false;
                lastPing = 0;
                life!.Cancel(); // Cancel queued starts and delayed corrections as well.
                break;
        }
    }

    // Send Play to the slowest player at the normal Wi-Fi deadline. Offset the
    // faster players' deadlines to preserve the start of the track on every PC.
    // Retries keep the same absolute deadline and sequence number.
    public long Dispatch(Cue cue, bool includeHost = true)
    {
        lock (gate)
        {
            if (host != null || socket == null) throw new InvalidOperationException("Start a room to control playback.");
            if (!cue.Valid || !available()) throw new InvalidOperationException("Choose a track and select your Spotify player.");
            var now = Time.Now;
            if (includeHost && peers.Values.Any(p => !p.Usable(now)))
                throw new InvalidOperationException("A laptop is still connecting or disconnected. Check the room before starting.");
            wait = Delay(now);
            var local = profile();
            var targets = peers.Where(x => x.Value.Usable(now)).Select(x =>
                (id: x.Key, peer: x.Value, advance: cue.Action == "play" ? x.Value.Profile.AdvanceFrom(local) : 0)).ToArray();
            int extra = targets.Select(t => t.advance).Prepend(0).Max();
            long due = now + (wait + extra) * 1000L;
            if (cue.Running && cue.Action is "observe" or "sync")
                cue = cue with { Position = Math.Min(86_400_000, cue.Position + wait) };
            var seq = ++sequence;
            var token = life!.Token;
            foreach (var (id, peer, advance) in targets)
            {
                long sendAt = due - advance * 1000L;
                var packet = new Packet("cue", id, seq, sendAt + peer.Link.Offset, Delay: wait, Command: cue);
                Send(peer.End, packet);
                _ = Retry(peer, packet, sendAt, token);
            }
            if (includeHost) receive(cue, due, token);
            return due;
        }
    }
    async Task Retry(Peer peer, Packet packet, long due, CancellationToken token)
    {
        try
        {
            for (int i = 0; i < 3; i++)
            {
                await Task.Delay(packet.Delay / 4, token);
                lock (gate)
                {
                    if (token.IsCancellationRequested || sequence != packet.Seq || peer.Ack >= packet.Seq) return;
                    if (Time.Now < due) Send(peer.End, packet);
                }
            }
            await Task.Delay(packet.Delay + 150, token);
            lock (gate)
            {
                if (!token.IsCancellationRequested && peer.Ack < packet.Seq && sequence == packet.Seq)
                    notice = $"No acknowledgement from {peer.Name}. Check playback and resync.";
            }
        }
        catch (OperationCanceledException) { }
    }

    public void Report(bool error) { lock (gate) status = error ? "Playback failed" : "Ready"; }
    public RoomView View()
    {
        lock (gate)
        {
            long now = Time.Now;
            if (socket == null) return new("idle", null, null, 100, [], null, false);
            if (host != null)
            {
                bool ok = locked && now - lastPing < 3_200_000;
                bool ended = life!.IsCancellationRequested;
                return new("guest", host.Address.ToString(), null, wait,
                    [new("Host", host.Address.ToString(), ping, ok ? "Connected" : ended ? "Ended" : "Connecting", ok)],
                    notice, ok, ended);
            }
            var local = profile();
            var list = peers.Values.Select(p => new Seat(p.Name, p.End.Address.ToString(), p.Link.Ping,
                now - p.Last >= 3_200_000 ? "Disconnected" : !p.Ready ? "No player" : !p.Locked ? "Measuring" : p.Status ?? "Connected",
                p.Usable(now), (p.Profile.StartMs != null && local.StartMs != null) || p.Profile.TrimMs != 0
                    ? p.Profile.AdvanceFrom(local) : null)).ToArray();
            return new("host", link!.Ip, code, Delay(now), list, notice, list.All(p => p.Ready));
        }
    }
    public void Dispose()
    {
        lock (gate)
        {
            if (socket == null) return;
            if (host != null) Send(host, new("leave", member));
            else foreach (var (id, peer) in peers) Send(peer.End, new("bye", id));
            life!.Cancel();
            socket.Dispose();
            life.Dispose();
            peers.Clear();
            socket = null;
            life = null;
            CryptographicOperations.ZeroMemory(key);
            code = null;
        }
    }
}
