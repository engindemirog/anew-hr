using System.Net;
using System.Net.Sockets;

namespace AnewHr.Application.Common.Integrations;

/// <summary>
/// Which network addresses a webhook may be sent to (spec 0024, Clarify, The address; AC-2; SSRF): only public internet
/// addresses. Refused are the IANA special-purpose and private blocks of Clarify; an IPv6 address that embeds an IPv4
/// one (IPv4-mapped <c>::ffff:0:0/96</c>, IPv4-compatible <c>::/96</c>, NAT64 <c>64:ff9b::/96</c>) is judged by the
/// IPv4 address it embeds, and the tunnel prefixes 6to4 (<c>2002::/16</c>) and Teredo (<c>2001::/32</c>) and the
/// local-use NAT64 prefix (<c>64:ff9b:1::/48</c>) are refused outright. Pure: no resolution, no configuration — the development receiver is decided by
/// <see cref="WebhookDestinations"/>, never here.
/// </summary>
public static class DestinationPolicy
{
    private static readonly (byte[] Prefix, int Bits)[] RefusedV4 =
    [
        (V4(0, 0, 0, 0), 8),
        (V4(10, 0, 0, 0), 8),
        (V4(100, 64, 0, 0), 10),
        (V4(127, 0, 0, 0), 8),
        (V4(169, 254, 0, 0), 16),
        (V4(172, 16, 0, 0), 12),
        (V4(192, 0, 0, 0), 24),
        (V4(192, 0, 2, 0), 24),
        (V4(192, 168, 0, 0), 16),
        (V4(198, 18, 0, 0), 15),
        (V4(198, 51, 100, 0), 24),
        (V4(203, 0, 113, 0), 24),
        (V4(224, 0, 0, 0), 4),
        (V4(240, 0, 0, 0), 4),
    ];

    private static readonly (byte[] Prefix, int Bits)[] RefusedV6 =
    [
        (V6("::"), 128),
        (V6("::1"), 128),
        (V6("100::"), 64),
        (V6("2001:db8::"), 32),
        (V6("fc00::"), 7),
        (V6("fe80::"), 10),
        (V6("fec0::"), 10),
        (V6("ff00::"), 8),

        // Tunnel prefixes: refused outright, their embedded address is not worth parsing for a receiver.
        (V6("2002::"), 16),
        (V6("2001::"), 32),

        // RFC 8215's local-use NAT64 prefix: refused outright, a local translator maps it into the network (review round 1, L-4).
        (V6("64:ff9b:1::"), 48),
    ];

    private static readonly (byte[] Prefix, int Bits)[] EmbeddingV6 =
    [
        (V6("::ffff:0:0"), 96),
        (V6("::"), 96),
        (V6("64:ff9b::"), 96),
    ];

    /// <summary>Whether <paramref name="address"/> is a public internet address a webhook may be sent to.</summary>
    public static bool IsAllowed(IPAddress address)
    {
        ArgumentNullException.ThrowIfNull(address);
        byte[] bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            return !RefusedV4.Any(r => Within(bytes, r.Prefix, r.Bits));
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6)
        {
            return false;
        }

        foreach ((byte[] prefix, int bits) in EmbeddingV6)
        {
            if (Within(bytes, prefix, bits))
            {
                return !RefusedV4.Any(r => Within(bytes[12..], r.Prefix, r.Bits));
            }
        }

        return !RefusedV6.Any(r => Within(bytes, r.Prefix, r.Bits));
    }

    private static bool Within(byte[] address, byte[] prefix, int bits)
    {
        if (address.Length != prefix.Length)
        {
            return false;
        }

        int whole = bits / 8;
        for (int i = 0; i < whole; i++)
        {
            if (address[i] != prefix[i])
            {
                return false;
            }
        }

        int rest = bits % 8;
        if (rest == 0)
        {
            return true;
        }

        int mask = 0xFF << (8 - rest) & 0xFF;
        return (address[whole] & mask) == (prefix[whole] & mask);
    }

    private static byte[] V4(byte a, byte b, byte c, byte d) => [a, b, c, d];

    private static byte[] V6(string text) => IPAddress.Parse(text).GetAddressBytes();
}
