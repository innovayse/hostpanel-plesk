using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the customer a create makes: Plesk is given the client's name and address, in the order its schema wants,
/// and a name or address it cannot carry is left out instead of refusing the order or reaching a log.
/// </summary>
public sealed class PleskCustomerIdentityTests
{
    /// <summary>Creates an account for a client and returns the body of the customer add.</summary>
    /// <param name="client">The client the host provides.</param>
    /// <returns>The request body of the <c>customer.add</c>.</returns>
    private static async Task<string> CustomerAddBodyAsync(PanelClientRef client)
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        await harness.Plugin.CreateAccountAsync(PleskHarness.Create() with { Client = client }, CancellationToken.None);

        return harness.Handler.Requests[1].Body;
    }

    /// <summary>The customer carries the client's name and e-mail address after the password, as the schema orders.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_SendsTheClientsNameAndAddress()
    {
        var body = await CustomerAddBodyAsync(new PanelClientRef("client-1", "client@example.com", "A Client"));

        body.Should().Contain("<gen_info><pname>A Client</pname><login>testuser</login><passwd>pass&lt;123&gt;&amp;" +
            "</passwd><email>client@example.com</email></gen_info>");
    }

    /// <summary>A client with no name is shown by the login, and one with no address sends none.</summary>
    /// <param name="name">The client's name.</param>
    /// <param name="email">The client's address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", "  ")]
    public async Task Create_FallsBackToTheLoginAndSendsNoAddress_WhenTheClientHasNeither(string? name, string? email)
    {
        var body = await CustomerAddBodyAsync(new PanelClientRef("client-1", email, name));

        body.Should().Contain("<pname>testuser</pname>").And.NotContain("<email>");
    }

    /// <summary>A name or address with a character the packet cannot hold is left out, and the order goes on.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_LeavesOutANameAndAddressThePacketCannotCarry()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);
        var client = new PanelClientRef("client-1", "bad\u0001@example.com", "Bad\u0002Name");

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create() with { Client = client },
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests[1].Body.Should().Contain("<pname>testuser</pname>").And.NotContain("<email>");
    }

    /// <summary>The client's name and address never reach a log line.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_KeepsTheClientsNameAndAddressOutOfTheLog()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        harness.Logger.Messages.Should().NotContain(m => m.Contains("A Client", StringComparison.Ordinal)
            || m.Contains("client@example.com", StringComparison.Ordinal));
    }
}
