using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for <see cref="PleskHostingAddresses"/>: which of the addresses Plesk lists a subscription gets.</summary>
public sealed class PleskHostingAddressesTests
{
    /// <summary>Builds a shared address.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The listed address.</returns>
    private static PleskAddress Shared(string address)
    {
        return new PleskAddress(address, PleskAddressType.Shared);
    }

    /// <summary>Builds an exclusive address.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The listed address.</returns>
    private static PleskAddress Exclusive(string address)
    {
        return new PleskAddress(address, PleskAddressType.Exclusive);
    }

    /// <summary>The address staff entered wins when Plesk lists it, whatever its type.</summary>
    [Fact]
    public void Choose_UsesThePreferredAddress_WhenPleskListsIt()
    {
        var listed = new[] { Shared("10.0.0.6"), Exclusive("10.0.0.5") };

        PleskHostingAddresses.Choose("10.0.0.5", listed).Should().Be("10.0.0.5");
    }

    /// <summary>An address Plesk does not list is not used; the first shared one is.</summary>
    [Fact]
    public void Choose_FallsBackToTheFirstSharedAddress_WhenThePreferredIsNotListed()
    {
        var listed = new[] { Exclusive("10.0.0.5"), Shared("10.0.0.6"), Shared("10.0.0.7") };

        PleskHostingAddresses.Choose("203.0.113.10", listed).Should().Be("10.0.0.6");
        PleskHostingAddresses.Choose(null, listed).Should().Be("10.0.0.6");
    }

    /// <summary>A shared IPv4 address comes before a shared IPv6 one, and IPv6 is used when it is all there is.</summary>
    [Fact]
    public void Choose_PrefersSharedIpv4_ButAcceptsSharedIpv6()
    {
        PleskHostingAddresses.Choose(null, [Shared("2001:db8::1"), Shared("10.0.0.6")]).Should().Be("10.0.0.6");
        PleskHostingAddresses.Choose(null, [Shared("2001:db8::1")]).Should().Be("2001:db8::1");
    }

    /// <summary>An exclusive address belongs to one subscription, so it is never picked on its own.</summary>
    [Fact]
    public void Choose_NeverPicksAnExclusiveAddressOnItsOwn()
    {
        PleskHostingAddresses.Choose(null, [Exclusive("10.0.0.5")]).Should().BeNull();
    }

    /// <summary>A node that lists no address gives none.</summary>
    [Fact]
    public void Choose_GivesNothing_WhenPleskListsNoAddress()
    {
        PleskHostingAddresses.Choose("10.0.0.5", []).Should().BeNull();
    }
}
