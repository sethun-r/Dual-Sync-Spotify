using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DualSync.Music;

namespace DualSync.Network;

record Link(string Name, string Ip, string Mask)
{
    public IPAddress Address => IPAddress.Parse(Ip);
    public bool Contains(IPAddress other)
    {
        if (other.AddressFamily != AddressFamily.InterNetwork) return false;
        var a = Address.GetAddressBytes();
        var b = other.GetAddressBytes();
        var m = IPAddress.Parse(Mask).GetAddressBytes();
        return Enumerable.Range(0, 4).All(i => (a[i] & m[i]) == (b[i] & m[i]));
    }
    public IPAddress Broadcast
    {
        get
        {
            var a = Address.GetAddressBytes();
            var m = IPAddress.Parse(Mask).GetAddressBytes();
            return new IPAddress(a.Select((b, i) => (byte)(b | ~m[i])).ToArray());
        }
    }
    public static Link[] All()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses
            .Where(u => u.Address.AddressFamily == AddressFamily.InterNetwork && u.PrefixLength is > 0 and < 31)
            .Select(u => new Link(n.Name, u.Address.ToString(), u.IPv4Mask.ToString()))).ToArray();
        }
        catch (NetworkInformationException) { return []; }
        catch (UnauthorizedAccessException) { return []; }
    }
}

record Packet(string Kind, Guid Member, long Seq = 0, long T1 = 0, long T2 = 0, long T3 = 0,
    string? Name = null, bool Ready = false, int? Ping = null, int Delay = 0, Cue? Command = null,
    string? State = null, StartProfile? Profile = null);
record Offer(string Name, string Ip);

static class Wire
{
    const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public static readonly byte[] Discover = "DualSync/1/find"u8.ToArray();
    public static readonly byte[] Advertise = "DualSync/1/room/"u8.ToArray();
    public static string Invite() => RandomNumberGenerator.GetString(Alphabet, 16);
    public static byte[] Key(string code)
    {
        code = code.Trim().ToUpperInvariant().Replace("-", "").Replace(" ", "");
        if (code.Length != 16 || !code.All(Alphabet.Contains)) throw new InvalidOperationException("Enter the 16-character room code.");
        return SHA256.HashData(Encoding.ASCII.GetBytes("DualSync/1/" + code));
    }

    // Each room has a fresh, out-of-band invite. Discovery never transmits it.
    public static byte[] Seal(byte[] key, Packet packet)
    {
        var clear = JsonSerializer.SerializeToUtf8Bytes(packet);
        var wire = new byte[28 + clear.Length];
        RandomNumberGenerator.Fill(wire.AsSpan(0, 12));
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(wire.AsSpan(0, 12), clear, wire.AsSpan(28), wire.AsSpan(12, 16));
        return wire;
    }
    public static Packet? Open(byte[] key, byte[] wire)
    {
        if (wire.Length is <= 28 or > 1400) return null;
        try
        {
            var clear = new byte[wire.Length - 28];
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(wire.AsSpan(0, 12), wire.AsSpan(28), wire.AsSpan(12, 16), clear);
            return JsonSerializer.Deserialize<Packet>(clear);
        }
        catch (CryptographicException) { return null; }
        catch (JsonException) { return null; }
    }
}
