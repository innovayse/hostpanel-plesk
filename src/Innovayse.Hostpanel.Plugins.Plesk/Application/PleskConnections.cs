using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;

namespace Innovayse.Hostpanel.Plugins.Plesk.Application;

/// <summary>
/// Turns the server the host sends with every call into the address and key this plugin talks to Plesk
/// with.
/// </summary>
public static class PleskConnections
{
    /// <summary>The port Plesk answers both its XML API and its panel on when the server has none saved.</summary>
    public const int DefaultPort = 8443;

    /// <summary>Builds the connection for a server.</summary>
    /// <param name="server">The server, with the credentials the host stores for it; the Plesk API key is its access
    /// hash.</param>
    /// <returns>
    /// The connection, or null when the server has no API key, the key is a value <see cref="PleskInputRules"/>
    /// refuses, or the host name or port cannot make an address. Nothing is sent to a server that has no usable
    /// connection.
    /// </returns>
    public static PleskConnection? From(PanelServerConnection server)
    {
        ArgumentNullException.ThrowIfNull(server);
        if (string.IsNullOrWhiteSpace(server.AccessHash) || !PleskInputRules.IsSendable(server.AccessHash))
        {
            return null;
        }

        // The scheme, the port, the IPv6 brackets and the refusal of a host name that is not one all come from the SDK.
        try
        {
            return new PleskConnection(PanelServerAddress.BaseUrl(server, DefaultPort), server.AccessHash, server);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
