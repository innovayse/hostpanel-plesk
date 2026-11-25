using System.Net;
using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures.Enums;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests that a key Plesk refuses, by an HTTP status or by an access error code, is answered as an access refusal by every
/// operation of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/> alike, and that the
/// panel's own text never reaches the log.
/// </summary>
public sealed class PleskAccessRefusalTests
{
    /// <summary>Runs one operation and reports how it answered.</summary>
    /// <param name="harness">The harness whose server refuses the key.</param>
    /// <param name="operation">The operation to run.</param>
    /// <returns>The outcome and the refusal reason of the answer.</returns>
    private static async Task<(PanelOperationOutcome Outcome, PanelRefusalReason? Reason)> RunAsync(
        PleskHarness harness, AccountOperation operation)
    {
        var account = PleskHarness.Account();
        var ct = CancellationToken.None;
        var plugin = harness.Plugin;
        switch (operation)
        {
            case AccountOperation.Create:
                var created = await plugin.CreateAccountAsync(PleskHarness.Create(), ct);
                return (created.Outcome, created.Reason);
            case AccountOperation.Suspend:
                var suspended = await plugin.SuspendAccountAsync(
                    new PanelSuspendContext(account.Server, account.Service, "Overdue"), ct);
                return (suspended.Outcome, suspended.Reason);
            case AccountOperation.Unsuspend:
                var unsuspended = await plugin.UnsuspendAccountAsync(account, ct);
                return (unsuspended.Outcome, unsuspended.Reason);
            case AccountOperation.Terminate:
                var terminated = await plugin.TerminateAccountAsync(
                    new PanelTerminateContext(account.Server, account.Service, "Cancelled"), ct);
                return (terminated.Outcome, terminated.Reason);
            case AccountOperation.ChangePackage:
                var changed = await plugin.ChangePackageAsync(
                    new PanelChangePackageContext(account.Server, account.Service, new PanelPackage("Unlimited")), ct);
                return (changed.Outcome, changed.Reason);
            case AccountOperation.ChangePassword:
                var password = await plugin.ChangePasswordAsync(
                    new PanelChangePasswordContext(account.Server, account.Service, "N3w&pass"), ct);
                return (password.Outcome, password.Reason);
            case AccountOperation.SingleSignOn:
                var link = await plugin.CreateSsoLinkAsync(
                    new PanelSsoContext(account.Server, account.Service, "203.0.113.50"), ct);
                return (link.Outcome, link.Reason);
            case AccountOperation.Usage:
                var usage = await plugin.GetUsageAsync(account, ct);
                return (usage.Outcome, usage.Reason);
            case AccountOperation.ListAccounts:
                var accounts = await plugin.ListAccountsAsync(new PanelListAccountsContext(account.Server, null), ct);
                return (accounts.Outcome, accounts.Reason);
            case AccountOperation.ListPackages:
                var packages = await plugin.ListPackagesAsync(new PanelListPackagesContext(account.Server), ct);
                return (packages.Outcome, packages.Reason);
            case AccountOperation.LoginDetails:
                var details = await plugin.GetLoginDetailsAsync(account, ct);
                return (details.Outcome, details.Reason);
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }

    /// <summary>Builds a harness whose server answers once with a status and a body.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The body.</param>
    /// <returns>The harness.</returns>
    private static PleskHarness Answering(HttpStatusCode status, string body)
    {
        var script = new ScriptedPleskHandler();
        script.Enqueue(status, body);
        return new PleskHarness(script);
    }

    /// <summary>A key Plesk rejects at the HTTP level is an access refusal for every operation, not a thrown fault.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="status">The HTTP status.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AccountOperation.Create, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.Suspend, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.Unsuspend, HttpStatusCode.Forbidden)]
    [InlineData(AccountOperation.Terminate, HttpStatusCode.Forbidden)]
    [InlineData(AccountOperation.ChangePackage, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.ChangePassword, HttpStatusCode.Forbidden)]
    [InlineData(AccountOperation.SingleSignOn, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.SingleSignOn, HttpStatusCode.Forbidden)]
    [InlineData(AccountOperation.Usage, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.ListAccounts, HttpStatusCode.Forbidden)]
    [InlineData(AccountOperation.ListPackages, HttpStatusCode.Unauthorized)]
    [InlineData(AccountOperation.LoginDetails, HttpStatusCode.Forbidden)]
    public async Task Operation_IsAccessDenied_WhenPleskAnswersUnauthorizedOrForbidden(
        AccountOperation operation, HttpStatusCode status)
    {
        var harness = Answering(status, string.Empty);

        var (outcome, reason) = await RunAsync(harness, operation);

        outcome.Should().Be(PanelOperationOutcome.Refused);
        reason.Should().Be(PanelRefusalReason.AccessDenied);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A key Plesk refuses in an error reply (wrong key, no permission) is an access refusal for every operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="body">The error reply.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(AccountOperation.Create, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.Suspend, PleskReplies.PermissionDenied)]
    [InlineData(AccountOperation.Unsuspend, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.Terminate, PleskReplies.PermissionDenied)]
    [InlineData(AccountOperation.ChangePackage, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.ChangePassword, PleskReplies.PermissionDenied)]
    [InlineData(AccountOperation.SingleSignOn, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.SingleSignOn, PleskReplies.PermissionDenied)]
    [InlineData(AccountOperation.Usage, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.ListAccounts, PleskReplies.PermissionDenied)]
    [InlineData(AccountOperation.ListPackages, PleskReplies.WrongKey)]
    [InlineData(AccountOperation.LoginDetails, PleskReplies.PermissionDenied)]
    public async Task Operation_IsAccessDenied_WhenPleskAnswersAnAccessErrorCode(
        AccountOperation operation, string body)
    {
        var harness = Answering(HttpStatusCode.OK, body);

        var (outcome, reason) = await RunAsync(harness, operation);

        outcome.Should().Be(PanelOperationOutcome.Refused);
        reason.Should().Be(PanelRefusalReason.AccessDenied);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>An error reply whose code is not an access code stays a refusal for another reason, never access denied.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task SingleSignOn_IsNotAccessDenied_WhenPleskRefusesWithAnotherCode()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);

        var (outcome, reason) = await RunAsync(harness, AccountOperation.SingleSignOn);

        outcome.Should().Be(PanelOperationOutcome.Refused);
        reason.Should().Be(PanelRefusalReason.Other);
    }

    /// <summary>The log records that the key was refused and nothing the panel said.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task SingleSignOn_LogsNothingOfThePanelsText_WhenTheKeyIsRefused()
    {
        var harness = Answering(HttpStatusCode.OK, PleskReplies.PermissionDenied);

        await RunAsync(harness, AccountOperation.SingleSignOn);

        harness.Logger.Messages.Should().Contain(m => m.Contains("refused the saved key"));
        harness.Logger.Messages.Should().NotContain(m => m.Contains("Permission denied"));
    }
}
