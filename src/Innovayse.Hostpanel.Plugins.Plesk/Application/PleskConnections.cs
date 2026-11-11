using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Application;

/// <summary>Turns the server the host sends with every call into the address and key this plugin talks to Plesk with.</summary>
public static class PleskConnections
{
    /// <summary>The port Plesk answers both its XML API and its panel on when the server has none saved.</summary>
    public const int DefaultPort = 8443;

    /// <summary>The highest valid TCP port.</summary>
    private const int MaxPort = 65535;

    /// <summary>Builds the connection for a server.</summary>
    /// <param name="server">The server, with the credentials the host stores for it; the Plesk API key is its access hash.</param>
    /// <returns>
    /// The connection, or null when the server has no API key, a control character in the key, or a host name or port that cannot make an address. Nothing is
    /// sent to a server that has no usable address.
    /// </returns>
    public static PleskConnection? From(PanelServerConnection server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (string.IsNullOrWhiteSpace(server.AccessHash) || string.IsNullOrWhiteSpace(server.Hostname)
            || PleskInputRules.HasControlCharacter(server.AccessHash))
        {
            return null;
        }

        var port = server.Port ?? DefaultPort;
        if (port is < 1 or > MaxPort || Uri.CheckHostName(server.Hostname) == UriHostNameType.Unknown)
        {
            return null;
        }

        // The builder writes an IPv6 literal in brackets and keeps a path or a user name out of the host.
        var scheme = server.UseSsl ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
        var address = new UriBuilder(scheme, server.Hostname, port).Uri.GetLeftPart(UriPartial.Authority);
        return new PleskConnection(address, server.AccessHash);
    }
}
