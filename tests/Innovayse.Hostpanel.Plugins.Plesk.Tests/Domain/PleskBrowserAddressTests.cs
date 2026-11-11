using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>
/// Tests for <see cref="PleskBrowserAddress"/>: how the browser's address is read the way Plesk will see
/// it.
/// </summary>
public sealed class PleskBrowserAddressTests
{
    /// <summary>A routable address is public and kept as it is.</summary>
    /// <param name="text">The address.</param>
    [Theory]
    [InlineData("203.0.113.50")]
    [InlineData("2001:db8::1")]
    [InlineData("172.32.0.1")]
    [InlineData("172.15.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("192.169.0.1")]
    public void Parse_ReadsARoutableAddressAsPublic(string text)
    {
        PleskBrowserAddress.Parse(text).Should().Be(new PleskBrowserAddress(text, false));
    }

    /// <summary>
    /// A private, shared or unique-local address is private: legitimate, but possibly an untrusted
    /// proxy.
    /// </summary>
    /// <param name="text">The address.</param>
    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.20")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    [InlineData("fd00::1")]
    [InlineData("fec0::1")]
    public void Parse_ReadsAPrivateAddressAsPrivate(string text)
    {
        PleskBrowserAddress.Parse(text).Should().Be(new PleskBrowserAddress(text, true));
    }

    /// <summary>An IPv4 browser behind a dual-stack listener is read as IPv4, the address Plesk will see.</summary>
    [Fact]
    public void Parse_ReadsAnIpv4MappedAddressAsIpv4()
    {
        PleskBrowserAddress.Parse("::ffff:203.0.113.50").Should().Be(new PleskBrowserAddress("203.0.113.50", false));
    }

    /// <summary>An IPv6 zone id names an interface of the host, not of the browser, so it is dropped.</summary>
    [Fact]
    public void Parse_DropsAnIpv6ZoneId()
    {
        PleskBrowserAddress.Parse("2001:db8::1%2").Should().Be(new PleskBrowserAddress("2001:db8::1", false));
    }

    /// <summary>
    /// Nothing, white space, text, loopback, the unspecified address, broadcast, "this network", link-local, multicast,
    /// reserved and cloud metadata addresses can belong to no browser, so no address is answered for them.
    /// </summary>
    /// <param name="text">The address.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("not-an-address")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("255.255.255.255")]
    [InlineData("0.1.2.3")]
    [InlineData("169.254.169.254")]
    [InlineData("169.254.10.10")]
    [InlineData("224.0.0.1")]
    [InlineData("239.255.255.250")]
    [InlineData("240.0.0.1")]
    [InlineData("ff02::1")]
    [InlineData("fe80::1")]
    [InlineData("fe80::1%2")]
    [InlineData("fd00:ec2::254")]
    [InlineData("100.100.100.200")]
    public void Parse_AnswersNothing_ForAnAddressNoBrowserCanHave(string? text)
    {
        PleskBrowserAddress.Parse(text).Should().BeNull();
    }
}
