using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Application;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests that a Plesk server and a service saved by Hostpanel's built-in provider keep working with this plugin: the
/// server has no port, uses HTTPS and carries the Plesk key in its access hash, and the service's provisioning
/// reference is the bare login the built-in provider returned.
/// </summary>
public sealed class PleskSavedServerTests
{
    /// <summary>
    /// Builds a server the way the built-in provider's rows read: no port, HTTPS, the key in the access hash, and the
    /// fields of other panels still holding values nothing here may use.
    /// </summary>
    /// <returns>The server connection.</returns>
    private static PanelServerConnection SavedServer()
    {
        return new PanelServerConnection(
            1, "node-1", "plesk.example.com", "10.0.0.5", null, true, "another-panel-user", PleskHarness.Key,
            "another-panel-token", "another-panel-account");
    }

    /// <summary>The plugin's default port is the one the built-in provider used when no port was configured.</summary>
    [Fact]
    public void DefaultPort_IsThePortTheBuiltInProviderUsed()
    {
        PleskConnections.DefaultPort.Should().Be(8443);
    }

    /// <summary>
    /// A server with no saved port is reached on Plesk's own port over HTTPS with the access hash as the key, whatever
    /// the user name, token or account id of the row hold.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_UsesTheAccessHashAndThePleskPort_WhateverTheOtherCredentialFieldsHold()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(SavedServer()), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.ControlPanelUrl.Should().Be("https://plesk.example.com:8443");
        harness.Handler.Requests.Should().OnlyContain(r =>
            r.Authority == "plesk.example.com:8443" && r.Key == PleskHarness.Key);
    }

    /// <summary>
    /// The reference the create answers is the bare login the built-in provider stored, and every later operation
    /// accepts that reference and addresses the customer by it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ProvisioningRef_IsTheBareLogin_AndLaterOperationsAcceptIt()
    {
        var create = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);
        var created = await create.Plugin.CreateAccountAsync(PleskHarness.Create(SavedServer()), CancellationToken.None);
        var service = new PanelService(7, created.ProvisioningRef);
        var suspend = PleskHarness.Scripted(PleskReplies.CustomerOk);

        var result = await suspend.Plugin.SuspendAccountAsync(
            new PanelSuspendContext(SavedServer(), service, "Overdue"), CancellationToken.None);

        created.ProvisioningRef.Should().Be(PleskHarness.Login);
        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        suspend.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Contain($"<login>{PleskHarness.Login}</login>");
    }
}
