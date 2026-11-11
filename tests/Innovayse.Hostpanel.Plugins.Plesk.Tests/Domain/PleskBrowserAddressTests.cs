using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskBrowserAddress"/>: how the browser's address is read the way Plesk will see it.</summary>
public sealed class PleskBrowserAddressTests
{
    /// <summary>A routable address is public and kept as it is.</summary>
    /// <param name="text">The address.</param>
    [Theory]
    [InlineData("203.0.113.50")]
    [InlineData("2001:db8::1")]
    [InlineData("172.32.0.1")]
    [InlineData("100.128.0.1")]
    public void Parse_ReadsARoutableAddressAsPublic(string text)
    {
        var address = PleskBrowserAddress.Parse(text);

        address.Class.Should().Be(PleskBrowserAddressClass.Public);
        address.Text.Should().Be(text);
    }

    /// <summary>A private, link-local, shared or unique-local address is private: legitimate, but possibly an untrusted proxy.</summary>
    /// <param name="text">The address.</param>
    [Theory]
    [InlineData("10.1.2.3")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.20")]
    [InlineData("169.254.10.10")]
    [InlineData("100.64.0.1")]
    [InlineData("fd00::1")]
    [InlineData("fe80::1")]
    public void Parse_ReadsAPrivateAddressAsPrivate(string text)
    {
        PleskBrowserAddress.Parse(text).Class.Should().Be(PleskBrowserAddressClass.Private);
    }

    /// <summary>An IPv4 browser behind a dual-stack listener is read as IPv4, the address Plesk will see.</summary>
    [Fact]
    public void Parse_ReadsAnIpv4MappedAddressAsIpv4()
    {
        var address = PleskBrowserAddress.Parse("::ffff:203.0.113.50");

        address.Text.Should().Be("203.0.113.50");
        address.Class.Should().Be(PleskBrowserAddressClass.Public);
    }

    /// <summary>Nothing, white space, text, loopback and the unspecified address are never a browser.</summary>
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
    public void Parse_ReadsALoopbackUnspecifiedOrMissingAddressAsUnusable(string? text)
    {
        var address = PleskBrowserAddress.Parse(text);

        address.Class.Should().Be(PleskBrowserAddressClass.Unusable);
        address.Text.Should().BeNull();
    }
}
