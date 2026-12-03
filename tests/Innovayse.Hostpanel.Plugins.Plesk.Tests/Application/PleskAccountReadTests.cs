using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the single account read and the name check of
/// <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>.
/// </summary>
public sealed class PleskAccountReadTests
{
    /// <summary>An active customer is read with its domain, the active status and the panel's address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_ReadsAnActiveCustomerWithItsDomain()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer, PleskReplies.ExistingSubscription);

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value.Should().Be(new PanelAccount("testuser", "example.com", PanelAccountStatus.Active, null,
            "https://plesk.example.com:8443"));
    }

    /// <summary>A disabled customer is read as suspended.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_ReadsADisabledCustomerAsSuspended()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SuspendedCustomer, PleskReplies.ExistingSubscription);

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Value!.Status.Should().Be(PanelAccountStatus.Suspended);
    }

    /// <summary>A customer with no subscription is read with no domain.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_HasNoDomain_WhenTheCustomerOwnsNoSubscription()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer, PleskReplies.NoSubscription);

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value!.Domain.Should().BeNull();
    }

    /// <summary>A customer Plesk positively does not hold is not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_IsNotFound_WhenPleskHoldsNoSuchCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>A refused lookup is unknown, not "no such customer": the call throws.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_Throws_WhenPleskRefusesTheLookup()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A key Plesk refuses is answered as access denied, not thrown.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_IsRefusedAsAccessDenied_WhenPleskRefusesTheKey()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PermissionDenied);

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.AccessDenied);
    }

    /// <summary>A server with no saved key is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_IsRefused_AndSendsNothing_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.GetAccountAsync(PleskHarness.Account(key: null), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>The SDK's account read check holds over a stand-in server that remembers its accounts.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task GetAccount_PassesTheSdkContractCheck()
    {
        var harness = new PleskHarness(new FakePleskServer());
        var server = PleskHarness.Server(FakePleskServer.ValidKey);
        var create = PleskHarness.Create(server) with { Package = new PanelPackage(FakePleskServer.PlanName) };
        var created = await harness.Plugin.CreateAccountAsync(create, CancellationToken.None);

        await ProvisioningContract.AssertAccountIsWellFormedAsync(harness.Plugin,
            new PanelAccountContext(server, new PanelService(7, created.ProvisioningRef)));
    }

    /// <summary>Well formed names are accepted and nothing is sent to Plesk to decide it.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CheckAccountNames_AcceptsWellFormedNames_WithoutContactingPlesk()
    {
        var harness = PleskHarness.Scripted();

        var check = await harness.Plugin.CheckAccountNamesAsync(
            new PanelAccountNamesContext("testuser", "example.com", PanelAccountNameUse.NewAccount),
            CancellationToken.None);

        check.Should().Be(PanelAccountNamesCheck.Accepted);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A name that is not given is not checked.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task CheckAccountNames_DoesNotCheckAMissingName()
    {
        var harness = PleskHarness.Scripted();

        var check = await harness.Plugin.CheckAccountNamesAsync(
            new PanelAccountNamesContext(null, null, PanelAccountNameUse.ExistingAccount), CancellationToken.None);

        check.Should().Be(PanelAccountNamesCheck.Accepted);
    }

    /// <summary>A blank name, or one the XML packet cannot carry, is refused, each name on its own.</summary>
    /// <param name="username">The user name.</param>
    /// <param name="domain">The domain.</param>
    /// <param name="usernameAccepted">Whether the user name is accepted.</param>
    /// <param name="domainAccepted">Whether the domain is accepted.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("  ", "example.com", false, true)]
    [InlineData("bad\u0001user", "example.com", false, true)]
    [InlineData("testuser", "", true, false)]
    [InlineData("testuser", "exa\u0000mple.com", true, false)]
    public async Task CheckAccountNames_RefusesABlankOrUnsendableName(string username, string domain,
        bool usernameAccepted, bool domainAccepted)
    {
        var harness = PleskHarness.Scripted();

        var check = await harness.Plugin.CheckAccountNamesAsync(
            new PanelAccountNamesContext(username, domain, PanelAccountNameUse.NewAccount), CancellationToken.None);

        check.Should().Be(new PanelAccountNamesCheck(usernameAccepted, domainAccepted));
    }
}
