using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Infrastructure;

/// <summary>
/// Tests for <see cref="PleskApiClient"/> on its own: a request that cannot be built never escapes as a format error and
/// never leaves, whatever the caller checked before.
/// </summary>
public sealed class PleskApiClientTests
{
    /// <summary>Builds a client over a scripted server that has no reply, so any request that leaves is a failure of the test.</summary>
    /// <returns>The client and the server it sends to.</returns>
    private static (PleskApiClient Client, ScriptedPleskHandler Server) Build()
    {
        var server = new ScriptedPleskHandler();
        return (new PleskApiClient(new StubPanelTransport(server), new CapturingLogger<PleskApiClient>()), server);
    }

    /// <summary>A reply past the size cap is refused, so a hostile endpoint cannot make the plugin hold it in memory.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_WhenTheReplyIsLargerThanTheCap()
    {
        var (client, server) = Build();
        server.Enqueue(new string('a', (int)PleskApiClient.MaxResponseBytes + 1));

        var act = () => client.FindCustomerAsync(new PleskConnection("https://plesk.example.com:8443", "key"), "user", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A key that cannot be an HTTP header value is reported as the plugin's own exception, and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenTheKeyCannotBeAHeader()
    {
        var (client, server) = Build();

        var act = () => client.FindCustomerAsync(new PleskConnection("https://plesk.example.com:8443", "bad\nkey"), "user", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }

    /// <summary>A value that cannot be written into the packet is reported as the plugin's own exception, and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenAValueCannotBeWrittenIntoThePacket()
    {
        var (client, server) = Build();

        var act = () => client.FindCustomerAsync(new PleskConnection("https://plesk.example.com:8443", "key"), "bad\u0001login", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }
}
