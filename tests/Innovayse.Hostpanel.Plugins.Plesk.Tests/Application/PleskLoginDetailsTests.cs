using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the login details of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>:
/// what the client is shown, that a stored password is never invented, and the answers for an account Plesk does not
/// hold or a read it cannot settle.
/// </summary>
public sealed class PleskLoginDetailsTests
{
    /// <summary>The details carry the login, the domain, the server's address and the panel's sign-in address.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_NameTheLoginTheDomainTheServerAndThePanel()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer, PleskReplies.ExistingSubscription);

        var result = await harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value.Should().Be(new PanelLoginDetails("testuser", null, "example.com", "10.0.0.5",
            "https://plesk.example.com:8443"));
    }

    /// <summary>A customer with no subscription is shown with no domain, not refused.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_HaveNoDomain_WhenTheCustomerOwnsNoSubscription()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer, PleskReplies.NoSubscription);

        var result = await harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value!.Domain.Should().BeNull();
    }

    /// <summary>A customer Plesk positively does not hold is not found, and the subscription is not asked for.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_AreNotFound_WhenPleskHoldsNoSuchCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A refused lookup is unknown, not "no such customer": the call throws.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_Throw_WhenPleskRefusesTheLookup()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A server with no saved key is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_AreRefused_AndSendNothing_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(key: null),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The SDK's checks hold over a stand-in server that remembers its accounts: the details of a held account are
    /// readable, the details of an unknown one are not found, and the key never shows in them.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_PassTheSdkContractChecks()
    {
        var harness = new PleskHarness(new FakePleskServer());
        var server = PleskHarness.Server(FakePleskServer.ValidKey);
        var create = PleskHarness.Create(server) with { Package = new PanelPackage(FakePleskServer.PlanName) };
        var created = await harness.Plugin.CreateAccountAsync(create, CancellationToken.None);

        var details = await ProvisioningContract.AssertLoginDetailsAreReadableAsync(harness.Plugin,
            new PanelAccountContext(server, new PanelService(7, created.ProvisioningRef)));
        await ProvisioningContract.AssertUnknownAccountLoginIsNotFoundAsync(harness.Plugin,
            new PanelAccountContext(server, new PanelService(8, "nobody")));

        ProvisioningContract.AssertHidesSecrets(details, FakePleskServer.ValidKey, PleskHarness.Password);
        details.Value!.Password.Should().BeNull("Plesk never reveals a stored password");
    }

    /// <summary>
    /// A customer that owns more than one subscription is shown by its primary one, the lowest id, which is the one the
    /// service was made with, whatever order Plesk lists them in.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task LoginDetails_NameThePrimarySubscription_WhenTheCustomerOwnsMore()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer, PleskReplies.TwoSubscriptions);

        var result = await harness.Plugin.GetLoginDetailsAsync(PleskHarness.Account(), CancellationToken.None);

        result.Value!.Domain.Should().Be("first.example.com");
    }
}
