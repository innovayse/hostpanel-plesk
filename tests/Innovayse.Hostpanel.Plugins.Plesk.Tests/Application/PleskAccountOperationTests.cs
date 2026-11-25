using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for suspend, unsuspend, terminate, change package and change password of
/// <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/> against a scripted Plesk
/// server: the packets it sends and how each refusal is told apart from an account that is already as asked or gone.
/// </summary>
public sealed class PleskAccountOperationTests
{
    /// <summary>Builds a suspend of the default account.</summary>
    /// <returns>The suspend context.</returns>
    private static PanelSuspendContext Suspend()
    {
        var account = PleskHarness.Account();
        return new PanelSuspendContext(account.Server, account.Service, "Overdue");
    }

    /// <summary>Builds a terminate of the default account.</summary>
    /// <returns>The terminate context.</returns>
    private static PanelTerminateContext Terminate()
    {
        var account = PleskHarness.Account();
        return new PanelTerminateContext(account.Server, account.Service, "Cancelled");
    }

    /// <summary>Suspending sets the customer's status to "disabled by administrator".</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_DisablesTheCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk);

        var result = await harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should().Contain("<customer><set>")
            .And.Contain("<status>16</status>");
    }

    /// <summary>A refused suspend of a customer that is already disabled is a success that changed nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_IsAlreadyApplied_WhenTheCustomerIsAlreadyDisabled()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.SuspendedCustomer);

        var result = await harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
    }

    /// <summary>A refused suspend of an active customer is a refusal, without the panel's text.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_IsRefused_WhenTheCustomerIsStillActive()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
    }

    /// <summary>A suspend of a customer Plesk positively does not hold is not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_IsNotFound_WhenPleskHoldsNoSuchCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer, PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>
    /// A refused suspend whose lookup cannot be read throws: the state is unknown, so the host
    /// retries.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_Throws_WhenTheStateCannotBeRead()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.BadGateway);

        var act = () => harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().NotContain("key is not found");
    }

    /// <summary>Unsuspending sets the customer's status back to active.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Unsuspend_ReEnablesTheCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk);

        var result = await harness.Plugin.UnsuspendAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should().Contain("<status>0</status>");
    }

    /// <summary>A refused unsuspend of a customer that is already active is a success that changed nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Unsuspend_IsAlreadyApplied_WhenTheCustomerIsAlreadyActive()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.UnsuspendAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
    }

    /// <summary>Terminating deletes the customer, which removes its subscription with it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Terminate_DeletesTheCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk);

        var result = await harness.Plugin.TerminateAccountAsync(Terminate(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should().Contain("<customer><del>");
    }

    /// <summary>
    /// A refused terminate of a customer Plesk positively reports gone is already applied, never not
    /// found.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Terminate_IsAlreadyApplied_WhenTheCustomerIsAlreadyGone()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer, PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.TerminateAccountAsync(Terminate(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
    }

    /// <summary>A refused terminate whose lookup cannot be read throws, never "already gone".</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Terminate_Throws_WhenTheAbsenceIsUnconfirmed()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.BadGateway);

        var act = () => harness.Plugin.TerminateAccountAsync(Terminate(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A refused terminate of a customer that is still there is a refusal.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Terminate_IsRefused_WhenTheCustomerRemains()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.TerminateAccountAsync(Terminate(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
    }

    /// <summary>Changing the package looks the plan up by name and switches the subscription to its guid.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackage_SwitchesToThePlanGuid()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanFound, PleskReplies.SubscriptionOk);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server,
            account.Service, new PanelPackage("Unlimited")), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests[0].Body.Should().Contain("<name>Unlimited</name>");
        harness.Handler.Requests[1].Body.Should().Contain("<switch-subscription>")
            .And.Contain("<plan-guid>plan-guid-4</plan-guid>");
    }

    /// <summary>
    /// Changing to a plan the server does not have is refused as an unknown package before any switch is
    /// sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackage_IsRefusedAsPackageUnknown_WhenThePlanDoesNotExist()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchPlan);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server,
            account.Service, new PanelPackage("Nope")), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.PackageUnknown);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A switch Plesk refuses for a customer it does not hold is not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackage_IsNotFound_WhenTheCustomerIsGone()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanFound, PleskReplies.NoSuchCustomer,
            PleskReplies.NoSuchCustomer);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server,
            account.Service, new PanelPackage("Unlimited")), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>
    /// Changing the password changes it for the panel customer and for the subscription's system
    /// user.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePassword_ChangesThePanelAndTheSystemUser()
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server,
            account.Service, "N3w&pass"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests.Should().HaveCount(2);
        harness.Handler.Requests[0].Body.Should().Contain("<customer><set>")
            .And.Contain("<passwd>N3w&amp;pass</passwd>");
        harness.Handler.Requests[1].Body.Should().Contain("<webspace><set>")
            .And.Contain("<owner-login>testuser</owner-login>")
            .And.Contain("<name>ftp_password</name><value>N3w&amp;pass</value>");
    }

    /// <summary>A password change for a customer Plesk does not hold is not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePassword_IsNotFound_WhenTheCustomerIsGone()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer, PleskReplies.NoSuchCustomer);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server,
            account.Service, "N3w&pass"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>
    /// A system user password Plesk refuses after the panel password changed is an unfinished change, not a refusal:
    /// the host must retry, because the two passwords have drifted apart and a refusal would leave them so.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePassword_Throws_WhenPleskRefusesTheSystemUserAfterThePanelPasswordChanged()
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk, PleskReplies.OtherRefusal);
        var account = PleskHarness.Account();

        var act = () => harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server,
            account.Service, "N3w&pass"), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().HaveCount(2);
        harness.Logger.Messages.Should().NotContain(m => m.Contains("N3w&pass", StringComparison.Ordinal));
    }

    /// <summary>
    /// A panel password Plesk refuses for a customer that exists changes nothing, so it is a refusal and the system
    /// user's password is never asked for.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePassword_IsRefused_WhenPleskRefusesThePanelPasswordOfAnExistingCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server,
            account.Service, "N3w&pass"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().HaveCount(2, "the customer lookup is the second request, no webspace.set");
        harness.Handler.Requests.Should().NotContain(r => r.Body.Contains("ftp_password", StringComparison.Ordinal));
    }

    /// <summary>
    /// A plan lookup Plesk refuses is unknown, not "no such plan": the change throws and no switch is
    /// sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackage_Throws_WhenThePlanLookupIsUnknown()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);
        var account = PleskHarness.Account();

        var act = () => harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server,
            account.Service, new PanelPackage("Unlimited")), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A package name the XML API cannot carry is an unknown package, refused unsent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackage_IsRefusedWithoutARequest_WhenThePackageHoldsAControlCharacter()
    {
        var harness = PleskHarness.Scripted();
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server,
            account.Service, new PanelPackage("Plan\n")), CancellationToken.None);

        result.Reason.Should().Be(PanelRefusalReason.PackageUnknown);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A password the XML API cannot carry is rejected, unsent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePassword_IsRejectedWithoutARequest_WhenThePasswordHoldsAControlCharacter()
    {
        var harness = PleskHarness.Scripted();
        var account = PleskHarness.Account();

        var result = await harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server,
            account.Service, "pa\0ss"), CancellationToken.None);

        result.Reason.Should().Be(PanelRefusalReason.PasswordRejected);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A reference with a control character is not one this plugin returned: the host's call is wrong, and
    /// nothing is sent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Operation_Throws_WhenTheReferenceHoldsAControlCharacter()
    {
        var harness = PleskHarness.Scripted();
        var context = new PanelAccountContext(PleskHarness.Server(), new PanelService(7, "bad\nuser"));

        var act = () => harness.Plugin.UnsuspendAccountAsync(context, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// A key Plesk refuses (HTTP 401) is an access refusal, the same for every operation (see
    /// <see cref="PleskAccessRefusalTests"/>), not an unfinished call.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_IsAccessDenied_WhenPleskRefusesTheKey()
    {
        var script = new ScriptedPleskHandler();
        script.Enqueue(System.Net.HttpStatusCode.Unauthorized, string.Empty);
        var harness = new PleskHarness(script);

        var result = await harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.AccessDenied);
    }

    /// <summary>A redirect is an error status: the plugin never follows it, so the key goes nowhere else.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Suspend_Throws_WhenPleskAnswersWithARedirect()
    {
        var script = new ScriptedPleskHandler();
        script.Enqueue(System.Net.HttpStatusCode.Redirect, string.Empty);
        var harness = new PleskHarness(script);

        var act = () => harness.Plugin.SuspendAccountAsync(Suspend(), CancellationToken.None);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.HttpStatus.Should().Be(302);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>An operation on an account needs its reference; only a create may lack one.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Operation_Throws_WhenTheServiceHasNoReference()
    {
        var harness = PleskHarness.Scripted();
        var context = new PanelAccountContext(PleskHarness.Server(), new PanelService(7, null));

        var act = () => harness.Plugin.UnsuspendAccountAsync(context, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }
}
