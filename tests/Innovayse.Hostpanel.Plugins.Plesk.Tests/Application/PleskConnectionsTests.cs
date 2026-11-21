using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for <see cref="PleskConnections"/>: how the server the host sends becomes an address and a
/// key.
/// </summary>
public sealed class PleskConnectionsTests
{
    /// <summary>Builds a server for a test.</summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The saved port.</param>
    /// <param name="useSsl">Whether the API is reached over HTTPS.</param>
    /// <param name="key">The Plesk key, held in the access hash.</param>
    /// <returns>The server.</returns>
    private static PanelServerConnection Server(string hostname = "plesk.example.com", int? port = null,
        bool useSsl = true, string? key = "test-key")
    {
        return new PanelServerConnection(1, "node-1", hostname, null, port, useSsl, null, key, null);
    }

    /// <summary>The default port is Plesk's own, and the key is the access hash.</summary>
    [Fact]
    public void From_UsesPleskDefaultPortAndTheAccessHash()
    {
        var connection = PleskConnections.From(Server());

        connection.Should().NotBeNull();
        connection!.BaseUrl.Should().Be("https://plesk.example.com:8443");
        connection.ApiKey.Should().Be("test-key");
    }

    /// <summary>A saved port and plain HTTP are honoured.</summary>
    [Fact]
    public void From_HonoursTheSavedPortAndScheme()
    {
        PleskConnections.From(Server(port: 8880, useSsl: false))!.BaseUrl.Should().Be("http://plesk.example.com:8880");
    }

    /// <summary>An IPv6 literal is written in brackets, whether or not the host already did.</summary>
    /// <param name="hostname">The host name.</param>
    [Theory]
    [InlineData("2001:db8::1")]
    [InlineData("[2001:db8::1]")]
    public void From_BracketsAnIpv6Literal(string hostname)
    {
        PleskConnections.From(Server(hostname))!.BaseUrl.Should().Be("https://[2001:db8::1]:8443");
    }

    /// <summary>
    /// A server without a key, a host name or a usable address makes no connection, so nothing is
    /// sent.
    /// </summary>
    /// <param name="hostname">The host name.</param>
    /// <param name="port">The saved port.</param>
    /// <param name="key">The key.</param>
    [Theory]
    [InlineData("plesk.example.com", null, null)]
    [InlineData("plesk.example.com", null, " ")]
    [InlineData("plesk.example.com", null, "bad\nkey")]
    [InlineData("plesk.example.com", null, "bad\0key")]
    [InlineData("", null, "test-key")]
    [InlineData(" ", null, "test-key")]
    [InlineData("plesk.example.com/evil", null, "test-key")]
    [InlineData("user@plesk.example.com", null, "test-key")]
    [InlineData("plesk.example.com%2e", null, "test-key")]
    [InlineData("plesk.example.com%20", null, "test-key")]
    [InlineData("plesk.example.com\t", null, "test-key")]
    [InlineData("plesk.example.com?x=1", null, "test-key")]
    [InlineData("user:pass@plesk.example.com", null, "test-key")]
    [InlineData("plesk.example.com", -1, "test-key")]
    [InlineData("plesk.example.com", 0, "test-key")]
    [InlineData("plesk.example.com", 70000, "test-key")]
    public void From_MakesNoConnection_WhenTheServerCannotBeAddressed(string hostname, int? port, string? key)
    {
        PleskConnections.From(Server(hostname, port, key: key)).Should().BeNull();
    }
}
