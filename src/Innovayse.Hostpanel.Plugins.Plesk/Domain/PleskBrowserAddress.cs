using System.Net;
using System.Net.Sockets;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The address of the browser that will open a single sign-on link, read the way Plesk will see it. Plesk binds a session
/// to this address and refuses it from any other, so a link issued without a usable address could not work. The ranges are
/// the ones the host never dials either: an address in them is never a browser, so no session is bound to it.
/// </summary>
/// <param name="Text">The normalised address, or null when <paramref name="Class"/> is <see cref="PleskBrowserAddressClass.Unusable"/>.</param>
/// <param name="Class">What kind of address it is.</param>
public sealed record PleskBrowserAddress(string? Text, PleskBrowserAddressClass Class)
{
    /// <summary>The first octet of "this network", 0.0.0.0/8.</summary>
    private const byte ThisNetworkOctet = 0;

    /// <summary>The first octet of the private network 10.0.0.0/8.</summary>
    private const byte TenNetworkOctet = 10;

    /// <summary>The first octet of the carrier-grade NAT network 100.64.0.0/10.</summary>
    private const byte SharedAddressOctet = 100;

    /// <summary>The first octet of the private network 172.16.0.0/12.</summary>
    private const byte SeventeenNetworkOctet = 172;

    /// <summary>The first octet of the private network 192.168.0.0/16.</summary>
    private const byte OneNinetyNetworkOctet = 192;

    /// <summary>The first octet of the link-local network 169.254.0.0/16, which holds the cloud metadata address.</summary>
    private const byte LinkLocalOctet = 169;

    /// <summary>The first octet from which IPv4 is multicast or reserved, 224.0.0.0/3.</summary>
    private const byte MulticastOctet = 224;

    /// <summary>The mask that reads the unique-local prefix (<c>fc00::/7</c>) of an IPv6 address.</summary>
    private const byte UniqueLocalMask = 0xFE;

    /// <summary>The unique-local prefix once masked.</summary>
    private const byte UniqueLocalPrefix = 0xFC;

    /// <summary>
    /// Cloud metadata endpoints that sit inside a range that would otherwise be called private (IPv6 unique local,
    /// carrier-grade NAT), so they are named one by one.
    /// </summary>
    private static readonly IPAddress[] MetadataEndpoints =
    [
        IPAddress.Parse("fd00:ec2::254"),
        IPAddress.Parse("100.100.100.200"),
    ];

    /// <summary>Reads an address the way Plesk will see the browser's connection.</summary>
    /// <param name="text">The address as the host reports it; null or white space when unknown.</param>
    /// <returns>
    /// The normalised address and its class. An IPv4 browser behind a dual-stack listener arrives as <c>::ffff:a.b.c.d</c>,
    /// which Plesk would never see, so it is read as IPv4, and an IPv6 zone id is dropped because it names an interface of
    /// the host, not of the browser. Anything that is not an address, loopback, unspecified, broadcast, link-local,
    /// multicast or reserved, and a cloud metadata address, is <see cref="PleskBrowserAddressClass.Unusable"/>.
    /// </returns>
    public static PleskBrowserAddress Parse(string? text)
    {
        if (!IPAddress.TryParse(text, out var address))
        {
            return new PleskBrowserAddress(null, PleskBrowserAddressClass.Unusable);
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            // Rebuilt from its bytes, which carry no scope id.
            address = new IPAddress(address.GetAddressBytes());
        }

        var kind = Classify(address);
        return new PleskBrowserAddress(kind == PleskBrowserAddressClass.Unusable ? null : address.ToString(), kind);
    }

    /// <summary>Classifies a normalised address.</summary>
    /// <param name="address">The address, without a zone id and not IPv4-mapped.</param>
    /// <returns>The class the address falls in.</returns>
    private static PleskBrowserAddressClass Classify(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)
            || address.Equals(IPAddress.IPv6Any)
            || address.Equals(IPAddress.Broadcast)
            || MetadataEndpoints.Contains(address))
        {
            return PleskBrowserAddressClass.Unusable;
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6 ? ClassifyV6(address) : ClassifyV4(address);
    }

    /// <summary>Classifies an IPv6 address that is not loopback, unspecified or a named metadata endpoint.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The class the address falls in.</returns>
    private static PleskBrowserAddressClass ClassifyV6(IPAddress address)
    {
        if (address.IsIPv6LinkLocal || address.IsIPv6Multicast)
        {
            return PleskBrowserAddressClass.Unusable;
        }

        // fc00::/7 is the unique local range, the IPv6 counterpart of the private ranges; fec0::/10 is its deprecated
        // site-local predecessor.
        var first = address.GetAddressBytes()[0];
        return address.IsIPv6SiteLocal || (first & UniqueLocalMask) == UniqueLocalPrefix
            ? PleskBrowserAddressClass.Private
            : PleskBrowserAddressClass.Public;
    }

    /// <summary>Classifies an IPv4 address that is not loopback, unspecified or broadcast.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The class the address falls in.</returns>
    private static PleskBrowserAddressClass ClassifyV4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes[0] == ThisNetworkOctet || (bytes[0] == LinkLocalOctet && bytes[1] == 254) || bytes[0] >= MulticastOctet)
        {
            return PleskBrowserAddressClass.Unusable;
        }

        var isPrivate = bytes[0] == TenNetworkOctet
            || (bytes[0] == SeventeenNetworkOctet && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == OneNinetyNetworkOctet && bytes[1] == 168)
            || (bytes[0] == SharedAddressOctet && bytes[1] is >= 64 and <= 127);
        return isPrivate ? PleskBrowserAddressClass.Private : PleskBrowserAddressClass.Public;
    }
}
