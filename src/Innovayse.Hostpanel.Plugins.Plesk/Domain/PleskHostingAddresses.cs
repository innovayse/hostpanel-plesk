using System.Net;
using System.Net.Sockets;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Domain;

/// <summary>
/// The rule that picks the address a new subscription is hosted on, from the addresses Plesk itself lists. It is a pure
/// choice: reading the list is the client's job.
/// </summary>
public static class PleskHostingAddresses
{
    /// <summary>Picks the address of a new subscription.</summary>
    /// <param name="preferred">The server's address as staff entered it, or null.</param>
    /// <param name="listed">The addresses Plesk lists.</param>
    /// <returns>
    /// <paramref name="preferred"/> when Plesk lists it, because staff usually enter the public address while a node
    /// behind NAT knows only its private one and refuses an address it does not hold; otherwise the first shared IPv4
    /// address, and when there is none the first shared IPv6 address. An exclusive address is never picked on its own,
    /// because it belongs to one subscription. Null when no address qualifies.
    /// </returns>
    public static string? Choose(string? preferred, IReadOnlyList<PleskAddress> listed)
    {
        ArgumentNullException.ThrowIfNull(listed);
        if (preferred is not null && listed.Any(a => string.Equals(a.Address, preferred, StringComparison.Ordinal)))
        {
            return preferred;
        }

        var shared = listed.Where(a => a.Type is PleskAddressType.Shared).Select(a => a.Address).ToList();
        return shared.Find(a => !IsIpv6(a)) ?? shared.FirstOrDefault();
    }

    /// <summary>Tells whether an address is written as IPv6.</summary>
    /// <param name="address">The address.</param>
    /// <returns><see langword="true"/> for an IPv6 address.</returns>
    private static bool IsIpv6(string address)
    {
        return IPAddress.TryParse(address, out var parsed) && parsed.AddressFamily == AddressFamily.InterNetworkV6;
    }
}
