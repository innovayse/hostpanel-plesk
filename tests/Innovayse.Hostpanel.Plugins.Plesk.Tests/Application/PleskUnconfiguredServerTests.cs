using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// A server with no saved key is a misconfiguration, not denied credentials: every operation on an account answers a
/// refusal for an unexplained reason and sends nothing.
/// </summary>
public sealed class PleskUnconfiguredServerTests
{
    /// <summary>Reduces an action result to what the theory compares.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The outcome and the reason.</returns>
    private static (PanelOperationOutcome Outcome, PanelRefusalReason? Reason) Describe(PanelActionResult result)
    {
        return (result.Outcome, result.Reason);
    }

    /// <summary>Reduces a single sign-on result to what the theory compares.</summary>
    /// <param name="result">The result.</param>
    /// <returns>The outcome and the reason.</returns>
    private static (PanelOperationOutcome Outcome, PanelRefusalReason? Reason) Describe(PanelSsoResult result)
    {
        return (result.Outcome, result.Reason);
    }

    /// <summary>
    /// Every operation on an account is refused as Other, and no request is sent, when the server has no
    /// key.
    /// </summary>
    /// <param name="operation">The operation.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AccountOperation.Suspend)]
    [InlineData(AccountOperation.Unsuspend)]
    [InlineData(AccountOperation.Terminate)]
    [InlineData(AccountOperation.ChangePackage)]
    [InlineData(AccountOperation.ChangePassword)]
    [InlineData(AccountOperation.SingleSignOn)]
    public async Task Operation_IsRefusedAsOther_AndSendsNothing_WhenTheServerHasNoKey(AccountOperation operation)
    {
        var harness = PleskHarness.Scripted();
        var account = PleskHarness.Account(key: null);
        var plugin = harness.Plugin;
        var ct = CancellationToken.None;

        var answer = operation switch
        {
            AccountOperation.Suspend => Describe(await plugin.SuspendAccountAsync(
                new PanelSuspendContext(account.Server, account.Service, "Overdue"), ct)),
            AccountOperation.Unsuspend => Describe(await plugin.UnsuspendAccountAsync(account, ct)),
            AccountOperation.Terminate => Describe(await plugin.TerminateAccountAsync(
                new PanelTerminateContext(account.Server, account.Service, "Cancelled"), ct)),
            AccountOperation.ChangePackage => Describe(await plugin.ChangePackageAsync(
                new PanelChangePackageContext(account.Server, account.Service, new PanelPackage("Unlimited")), ct)),
            AccountOperation.ChangePassword => Describe(await plugin.ChangePasswordAsync(
                new PanelChangePasswordContext(account.Server, account.Service, "N3w&pass"), ct)),
            AccountOperation.SingleSignOn => Describe(await plugin.CreateSsoLinkAsync(
                new PanelSsoContext(account.Server, account.Service, "203.0.113.50"), ct)),
            _ => throw new ArgumentOutOfRangeException(nameof(operation), operation,
                "The theory covers every operation."),
        };

        answer.Should().Be((PanelOperationOutcome.Refused, (PanelRefusalReason?)PanelRefusalReason.Other));
        harness.Handler.Requests.Should().BeEmpty();
    }
}
