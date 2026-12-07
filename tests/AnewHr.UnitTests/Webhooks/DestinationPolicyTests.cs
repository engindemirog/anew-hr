using System.Net;
using AnewHr.Application.Common.Integrations;
using Shouldly;

namespace AnewHr.UnitTests.Webhooks;

/// <summary>
/// Spec 0024, AC-2: every refused range of Clarify — an address inside it, its first and last address — and the public
/// addresses right outside each boundary; IPv6 forms that embed an IPv4 address are judged by it; 6to4 and Teredo are
/// refused outright, and so is the local-use NAT64 prefix (review round 1, L-4).
/// </summary>
public sealed class DestinationPolicyTests
{
    /// <summary>Each refused range with its first and last address and one address just outside on each side (public).</summary>
    public static TheoryData<string, string, string, string?, string?> Ranges => new()
    {
        { "0.0.0.0/8", "0.0.0.0", "0.255.255.255", null, "1.0.0.0" },
        { "10.0.0.0/8", "10.0.0.0", "10.255.255.255", "9.255.255.255", "11.0.0.0" },
        { "100.64.0.0/10", "100.64.0.0", "100.127.255.255", "100.63.255.255", "100.128.0.0" },
        { "127.0.0.0/8", "127.0.0.0", "127.255.255.255", "126.255.255.255", "128.0.0.0" },
        { "169.254.0.0/16", "169.254.0.0", "169.254.255.255", "169.253.255.255", "169.255.0.0" },
        { "172.16.0.0/12", "172.16.0.0", "172.31.255.255", "172.15.255.255", "172.32.0.0" },
        { "192.0.0.0/24", "192.0.0.0", "192.0.0.255", "191.255.255.255", "192.0.1.0" },
        { "192.0.2.0/24", "192.0.2.0", "192.0.2.255", "192.0.1.255", "192.0.3.0" },
        { "192.168.0.0/16", "192.168.0.0", "192.168.255.255", "192.167.255.255", "192.169.0.0" },
        { "198.18.0.0/15", "198.18.0.0", "198.19.255.255", "198.17.255.255", "198.20.0.0" },
        { "198.51.100.0/24", "198.51.100.0", "198.51.100.255", "198.51.99.255", "198.51.101.0" },
        { "203.0.113.0/24", "203.0.113.0", "203.0.113.255", "203.0.112.255", "203.0.114.0" },
        { "224.0.0.0/4", "224.0.0.0", "239.255.255.255", "223.255.255.255", null },
        { "240.0.0.0/4", "240.0.0.0", "255.255.255.255", null, null },
        { "::/128", "::", "::", null, null },
        { "::1/128", "::1", "::1", null, null },
        { "100::/64", "100::", "100::ffff:ffff:ffff:ffff", "ff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "100:0:0:1::" },
        { "2001:db8::/32", "2001:db8::", "2001:db8:ffff:ffff:ffff:ffff:ffff:ffff", "2001:db7:ffff:ffff:ffff:ffff:ffff:ffff", "2001:db9::" },
        { "fc00::/7", "fc00::", "fdff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "fbff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", null },
        { "fe80::/10", "fe80::", "febf:ffff:ffff:ffff:ffff:ffff:ffff:ffff", null, null },
        { "fec0::/10", "fec0::", "feff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", null, null },
        { "ff00::/8", "ff00::", "ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff", null, null },
        { "2002::/16 (6to4)", "2002::", "2002:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "2001:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "2003::" },
        { "2001::/32 (Teredo)", "2001::", "2001:0:ffff:ffff:ffff:ffff:ffff:ffff", "2000:ffff:ffff:ffff:ffff:ffff:ffff:ffff", "2001:1::" },

        // Review round 1, L-4: RFC 8215's local-use NAT64 prefix, refused outright (a local translator maps it inside).
        { "64:ff9b:1::/48 (local-use NAT64)", "64:ff9b:1::", "64:ff9b:1:ffff:ffff:ffff:ffff:ffff", "64:ff9b:0:ffff:ffff:ffff:ffff:ffff", "64:ff9b:2::" },
    };

    [Theory]
    [MemberData(nameof(Ranges))]
    public void AC2_each_refused_range_is_refused_from_its_first_to_its_last_address_and_its_neighbours_are_allowed(string range, string first, string last, string? before, string? after)
    {
        DestinationPolicy.IsAllowed(IPAddress.Parse(first)).ShouldBeFalse(range);
        DestinationPolicy.IsAllowed(IPAddress.Parse(last)).ShouldBeFalse(range);
        if (before is not null)
        {
            DestinationPolicy.IsAllowed(IPAddress.Parse(before)).ShouldBeTrue($"{before} is outside {range}");
        }

        if (after is not null)
        {
            DestinationPolicy.IsAllowed(IPAddress.Parse(after)).ShouldBeTrue($"{after} is outside {range}");
        }
    }

    [Theory]
    [InlineData("169.254.169.254")]
    [InlineData("fd00:ec2::254")]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("192.168.1.10")]
    [InlineData("172.20.0.5")]
    [InlineData("100.100.100.100")]
    [InlineData("255.255.255.255")]
    [InlineData("fe80::1")]
    public void AC2_metadata_private_loopback_and_link_local_addresses_are_refused(string address) =>
        DestinationPolicy.IsAllowed(IPAddress.Parse(address)).ShouldBeFalse(address);

    [Theory]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:169.254.169.254")]
    [InlineData("::ffff:192.168.0.1")]
    [InlineData("::127.0.0.1")]
    [InlineData("::10.0.0.1")]
    [InlineData("64:ff9b::7f00:1")]
    [InlineData("64:ff9b::10.0.0.1")]
    [InlineData("64:ff9b::a9fe:a9fe")]
    [InlineData("2002:7f00:1::")]
    [InlineData("2002:c0a8:101::1")]
    [InlineData("2002:5db8:d822::1")]
    [InlineData("2001:0:4136:e378:8000:63bf:3fff:fdd2")]
    [InlineData("2001:0:7f00:1::")]
    public void AC2_ipv6_forms_of_private_and_loopback_ipv4_addresses_are_refused(string address) =>
        DestinationPolicy.IsAllowed(IPAddress.Parse(address)).ShouldBeFalse(address);

    /// <summary>Review round 1, L-4: the local-use NAT64 prefix is refused whatever it embeds, a public address too.</summary>
    [Theory]
    [InlineData("64:ff9b:1::a00:1")]
    [InlineData("64:ff9b:1::7f00:1")]
    [InlineData("64:ff9b:1::5db8:d70e")]
    [InlineData("64:ff9b:1:ab::1")]
    public void L4_the_local_use_nat64_prefix_is_refused_whatever_it_embeds(string address) =>
        DestinationPolicy.IsAllowed(IPAddress.Parse(address)).ShouldBeFalse(address);

    [Theory]
    [InlineData("::ffff:93.184.215.14")]
    [InlineData("::93.184.215.14")]
    [InlineData("64:ff9b::5db8:d70e")]
    public void AC2_ipv6_forms_of_a_public_ipv4_address_are_judged_by_it(string address) =>
        DestinationPolicy.IsAllowed(IPAddress.Parse(address)).ShouldBeTrue(address);

    [Theory]
    [InlineData("93.184.215.14")]
    [InlineData("8.8.8.8")]
    [InlineData("1.1.1.1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("2a00:1450:4001:80b::200e")]
    public void AC2_public_addresses_are_allowed(string address) =>
        DestinationPolicy.IsAllowed(IPAddress.Parse(address)).ShouldBeTrue(address);

    [Fact]
    public void AC2_a_scoped_link_local_address_is_refused_whatever_its_scope() =>
        DestinationPolicy.IsAllowed(new IPAddress(IPAddress.Parse("fe80::1").GetAddressBytes(), 7)).ShouldBeFalse();
}
