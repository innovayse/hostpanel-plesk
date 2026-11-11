using System.Collections.Frozen;
using System.Net;
using System.Net.Sockets;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The address of the browser that will open a single sign-on link, read the way Plesk will see it. Plesk binds a
/// session to this address and refuses it from any other, so a link issued without a usable address could not work. The
/// ranges are the ones the host never dials either: an address in them is never a browser, so <see cref="Parse"/>
/// answers nothing for it.
/// </summary>
/// <param name="Text">The normalised address, never empty.</param>
/// <param name="IsPrivate">Whether the address is on a private network: legitimate there, but also what a proxy that
/// was not trusted looks like.</param>
public sealed record PleskBrowserAddress(string Text, bool IsPrivate)
{
    /// <summary>The first octet of "this network", 0.0.0.0/8.</summary>
    private const byte ThisNetworkFirstOctet = 0;

    /// <summary>The first octet of the private block 10.0.0.0/8 (RFC 1918).</summary>
    private const byte Rfc1918Block10FirstOctet = 10;

    /// <summary>The first octet of the private block 172.16.0.0/12 (RFC 1918).</summary>
    private const byte Rfc1918Block172FirstOctet = 172;

    /// <summary>The lowest second octet of the private block 172.16.0.0/12.</summary>
    private const byte Rfc1918Block172SecondOctetMin = 16;

    /// <summary>The highest second octet of the private block 172.16.0.0/12.</summary>
    private const byte Rfc1918Block172SecondOctetMax = 31;

    /// <summary>The first octet of the private block 192.168.0.0/16 (RFC 1918).</summary>
    private const byte Rfc1918Block192FirstOctet = 192;

    /// <summary>The second octet of the private block 192.168.0.0/16.</summary>
    private const byte Rfc1918Block192SecondOctet = 168;

    /// <summary>
    /// The first octet of the link-local block 169.254.0.0/16, which holds the cloud metadata
    /// address.
    /// </summary>
    private const byte LinkLocalFirstOctet = 169;

    /// <summary>The second octet of the link-local block 169.254.0.0/16.</summary>
    private const byte LinkLocalSecondOctet = 254;

    /// <summary>The first octet of the carrier-grade NAT block 100.64.0.0/10 (RFC 6598).</summary>
    private const byte SharedAddressFirstOctet = 100;

    /// <summary>The lowest second octet of the carrier-grade NAT block 100.64.0.0/10.</summary>
    private const byte SharedAddressSecondOctetMin = 64;

    /// <summary>The highest second octet of the carrier-grade NAT block 100.64.0.0/10.</summary>
    private const byte SharedAddressSecondOctetMax = 127;

    /// <summary>The first octet from which IPv4 is multicast or reserved, 224.0.0.0/3.</summary>
    private const byte MulticastAndReservedFirstOctet = 224;

    /// <summary>The mask that reads the unique-local prefix (<c>fc00::/7</c>) of an IPv6 address.</summary>
    private const byte UniqueLocalMask = 0xFE;

    /// <summary>The unique-local prefix once masked.</summary>
    private const byte UniqueLocalPrefix = 0xFC;

    /// <summary>
    /// Cloud metadata endpoints that sit inside a range that would otherwise be called private (IPv6 unique local,
    /// carrier-grade NAT), so they are named one by one. They are kept as text in a frozen set, so nothing about them
    /// can change after the type is loaded.
    /// </summary>
    private static readonly FrozenSet<string> MetadataEndpoints = new[] { "fd00:ec2::254",
        "100.100.100.200" }.ToFrozenSet();

    /// <summary>Reads an address the way Plesk will see the browser's connection.</summary>
    /// <param name="text">The address as the host reports it; null or white space when unknown.</param>
    /// <returns>
    /// The normalised address, or null when no browser can have it. An IPv4 browser behind a dual-stack listener
    /// arrives as <c>::ffff:a.b.c.d</c>, which Plesk would never see, so it is read as IPv4, and an IPv6 zone id is
    /// dropped because it names an interface of the host, not of the browser. Null is answered for anything that is not
    /// an address, loopback, unspecified, broadcast, link-local, multicast or reserved, and for a cloud metadata
    /// address.
    /// </returns>
    public static PleskBrowserAddress? Parse(string? text)
    {
        if (!IPAddress.TryParse(text, out var address))
        {
            return null;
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

        if (IsNeverABrowser(address))
        {
            return null;
        }

        var isPrivate = address.AddressFamily == AddressFamily.InterNetworkV6 ? IsPrivateV6(address)
            : IsPrivateV4(address);
        return new PleskBrowserAddress(address.ToString(), isPrivate);
    }

    /// <summary>
    /// Tells whether no browser can have an address: loopback, unspecified, broadcast, link-local, multicast,
    /// reserved or cloud metadata.
    /// </summary>
    /// <param name="address">The address, without a zone id and not IPv4-mapped.</param>
    /// <returns><see langword="true"/> when the address is in one of those ranges.</returns>
    private static bool IsNeverABrowser(IPAddress address)
    {
        if (IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.IPv6Any)
            || MetadataEndpoints.Contains(address.ToString()))
        {
            return true;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            return address.IsIPv6LinkLocal || address.IsIPv6Multicast;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == ThisNetworkFirstOctet
            || (bytes[0] == LinkLocalFirstOctet && bytes[1] == LinkLocalSecondOctet)
            || bytes[0] >= MulticastAndReservedFirstOctet;
    }

    /// <summary>Tells whether an IPv6 address is on a private network.</summary>
    /// <param name="address">The address.</param>
    /// <returns>
    /// <see langword="true"/> for a unique-local (<c>fc00::/7</c>) or the deprecated site-local
    /// address.
    /// </returns>
    private static bool IsPrivateV6(IPAddress address)
    {
        var first = address.GetAddressBytes()[0];
        return address.IsIPv6SiteLocal || (first & UniqueLocalMask) == UniqueLocalPrefix;
    }

    /// <summary>Tells whether an IPv4 address is on a private or carrier-grade NAT network.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> for RFC 1918 and RFC 6598 addresses.</returns>
    private static bool IsPrivateV4(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        return bytes[0] == Rfc1918Block10FirstOctet
            || (bytes[0] == Rfc1918Block172FirstOctet
                && bytes[1] is >= Rfc1918Block172SecondOctetMin and <= Rfc1918Block172SecondOctetMax)
            || (bytes[0] == Rfc1918Block192FirstOctet && bytes[1] == Rfc1918Block192SecondOctet)
            || (bytes[0] == SharedAddressFirstOctet
                && bytes[1] is >= SharedAddressSecondOctetMin and <= SharedAddressSecondOctetMax);
    }
}
