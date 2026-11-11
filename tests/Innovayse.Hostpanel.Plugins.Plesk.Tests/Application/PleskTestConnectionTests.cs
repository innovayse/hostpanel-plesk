using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the connection test of
/// <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>:
/// it answers instead of throwing, whatever the server does, and it builds the address from the server the host sends.
/// </summary>
public sealed class PleskTestConnectionTests
{
    /// <summary>A reachable server with a good key reports its version and customer count.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Connected_ReportsTheVersionAndTheCustomerCount()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ServerStat);

        var result = await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.Connected);
        result.Version.Should().Be("18.0.82");
        result.AccountCount.Should().Be(42);
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Be("<packet><server><get><stat /></get></server></packet>");
    }

    /// <summary>
    /// The plugin's own port is used when the server has none saved, and the saved one and the scheme when it
    /// has.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Address_FollowsTheServersPortAndScheme()
    {
        var defaultPort = PleskHarness.Scripted(PleskReplies.ServerStat);
        var savedPort = PleskHarness.Scripted(PleskReplies.ServerStat);
        var plain = new PanelServerConnection(1, "node-1", "plesk.example.com", null, 8880, false, null,
            PleskHarness.Key, null);

        await defaultPort.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);
        await savedPort.Plugin.TestConnectionAsync(new PanelTestConnectionContext(plain), CancellationToken.None);

        defaultPort.Handler.Requests.Single().Authority.Should().Be("plesk.example.com:8443");
        savedPort.Handler.Requests.Single().Authority.Should().Be("plesk.example.com:8880");
    }

    /// <summary>A server with no saved key is not configured, and nothing is sent to it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task NotConfigured_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.TestConnectionAsync(
            new PanelTestConnectionContext(PleskHarness.Server(key: null)), CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.NotConfigured);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A key with a control character cannot be sent: the server counts as not configured, and nothing is
    /// sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task NotConfigured_WhenTheKeyHoldsAControlCharacter()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server(key:
            "bad\nkey")), CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.NotConfigured);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A key Plesk refuses, in a packet or at the HTTP level, is an authentication failure.</summary>
    /// <param name="status">The HTTP status of the reply.</param>
    /// <param name="body">The reply body.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(HttpStatusCode.OK, PleskReplies.WrongKey)]
    [InlineData(HttpStatusCode.Unauthorized, "")]
    [InlineData(HttpStatusCode.Forbidden, "")]
    public async Task AuthenticationFailed_WhenPleskRefusesTheKey(HttpStatusCode status, string body)
    {
        var script = new ScriptedPleskHandler();
        script.Enqueue(status, body);
        var harness = new PleskHarness(script);

        var result = await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.AuthenticationFailed);
        result.Version.Should().BeNull();
        result.AccountCount.Should().BeNull();
    }

    /// <summary>
    /// A server that errors, answers something else, or cannot be reached is unreachable, never an
    /// exception.
    /// </summary>
    /// <param name="scenario">What the stand-in server does.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("bad-gateway")]
    [InlineData("not-plesk")]
    [InlineData("no-connection")]
    public async Task Unreachable_WhenPleskDoesNotAnswerLikePlesk(string scenario)
    {
        var script = new ScriptedPleskHandler();
        switch (scenario)
        {
            case "bad-gateway":
                script.Enqueue(HttpStatusCode.BadGateway, "Bad Gateway");
                break;
            case "not-plesk":
                script.Enqueue(PleskReplies.BadGateway);
                break;
            default:
                script.EnqueueFailure(new HttpRequestException("No connection could be made to 203.0.113.9"));
                break;
        }

        var harness = new PleskHarness(script);

        var result = await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.Unreachable);
        harness.Logger.Messages.Should().NotContain(m => m.Contains("203.0.113.9"));
    }

    /// <summary>
    /// A statistics reply without the statistics is not a Plesk answer: the server counts as
    /// unreachable.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Unreachable_WhenTheStatisticsAreMissing()
    {
        var harness = PleskHarness.Scripted("<packet><server><get><result><status>ok</status></result></get>" +
            "</server></packet>");

        var result = await harness.Plugin.TestConnectionAsync(new PanelTestConnectionContext(PleskHarness.Server()),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelConnectionOutcome.Unreachable);
    }
}
