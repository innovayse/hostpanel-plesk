using System.Net;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The address of the browser that will open a single sign-on link, read the way Plesk will see it. Plesk binds a session
/// to this address and refuses it from any other, so a link issued without a usable address could not work.
/// </summary>
/// <param name="Text">The normalised address, or null when <paramref name="Class"/> is <see cref="PleskBrowserAddressClass.Unusable"/>.</param>
/// <param name="Class">What kind of address it is.</param>
public sealed record PleskBrowserAddress(string? Text, PleskBrowserAddressClass Class)
{
    /// <summary>The first octet of the private network 10.0.0.0/8.</summary>
    private const byte TenNetworkOctet = 10;

    /// <summary>The first octet of the private network 172.16.0.0/12.</summary>
    private const byte SeventeenNetworkOctet = 172;

    /// <summary>The first octet of the private network 192.168.0.0/16.</summary>
    private const byte OneNinetyNetworkOctet = 192;

    /// <summary>The first octet of the link-local network 169.254.0.0/16.</summary>
    private const byte LinkLocalOctet = 169;

    /// <summary>The first octet of the carrier-grade NAT network 100.64.0.0/10.</summary>
    private const byte SharedAddressOctet = 100;

    /// <summary>The mask that reads the unique-local prefix (<c>fc00::/7</c>) of an IPv6 address.</summary>
    private const byte UniqueLocalMask = 0xFE;

    /// <summary>The unique-local prefix once masked.</summary>
    private const byte UniqueLocalPrefix = 0xFC;

    /// <summary>Reads an address the way Plesk will see the browser's connection.</summary>
    /// <param name="text">The address as the host reports it; null or white space when unknown.</param>
    /// <returns>
    /// The normalised address and its class. An IPv4 browser behind a dual-stack listener arrives as <c>::ffff:a.b.c.d</c>,
    /// which Plesk would never see, so it is read as IPv4. Anything that is not an address, and loopback or unspecified, is
    /// <see cref="PleskBrowserAddressClass.Unusable"/>.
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

        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return new PleskBrowserAddress(null, PleskBrowserAddressClass.Unusable);
        }

        var kind = IsPrivate(address) ? PleskBrowserAddressClass.Private : PleskBrowserAddressClass.Public;
        return new PleskBrowserAddress(address.ToString(), kind);
    }

    /// <summary>Tells whether an address is on a private or link-local network.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> for a private IPv4 network, carrier-grade NAT, link-local, site-local or unique-local address.</returns>
    private static bool IsPrivate(IPAddress address)
    {
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 4)
        {
            return bytes[0] == TenNetworkOctet
                || (bytes[0] == SeventeenNetworkOctet && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == OneNinetyNetworkOctet && bytes[1] == 168)
                || (bytes[0] == LinkLocalOctet && bytes[1] == 254)
                || (bytes[0] == SharedAddressOctet && bytes[1] is >= 64 and <= 127);
        }

        return address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || (bytes[0] & UniqueLocalMask) == UniqueLocalPrefix;
    }
}
