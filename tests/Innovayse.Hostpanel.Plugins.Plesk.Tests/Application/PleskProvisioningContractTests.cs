using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Runs the SDK's <see cref="ProvisioningContract"/> checks against the plugin over a stand-in Plesk server that
/// remembers its accounts, so each promise of <see cref="IProvisioningPanelPlugin"/> that the compiler cannot see is
/// proved by repeating the operation: idempotent retries, outcomes instead of exceptions, and no secret in a result.
/// </summary>
public sealed class PleskProvisioningContractTests
{
    /// <summary>Builds the server connection with the key the stand-in accepts.</summary>
    /// <returns>The server.</returns>
    private static PanelServerConnection Server()
    {
        return PleskHarness.Server(FakePleskServer.ValidKey);
    }

    /// <summary>Builds the create every check repeats, on the plan the stand-in holds.</summary>
    /// <returns>The create context.</returns>
    private static PanelCreateAccountContext Create()
    {
        return PleskHarness.Create(Server()) with { Package = new PanelPackage(FakePleskServer.PlanName) };
    }

    /// <summary>Builds the harness over a fresh stand-in server and creates the account the checks work on.</summary>
    /// <returns>The harness and the account's context.</returns>
    private static async Task<(PleskHarness Harness, PanelAccountContext Account)> WithAnAccountAsync()
    {
        var harness = new PleskHarness(new FakePleskServer());
        var created = await harness.Plugin.CreateAccountAsync(Create(), CancellationToken.None);
        created.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        return (harness, new PanelAccountContext(Server(), new PanelService(7, created.ProvisioningRef)));
    }

    /// <summary>A repeated create ends in the same state and answers the same reference.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsIdempotent()
    {
        var harness = new PleskHarness(new FakePleskServer());

        var first = await ProvisioningContract.AssertCreateIsIdempotentAsync(harness.Plugin, Create());

        first.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        first.ProvisioningRef.Should().Be(PleskHarness.Login);
        ((FakePleskServer)harness.Handler).CustomerCount.Should().Be(1,
            "the repeats must not create a second customer");
    }

    /// <summary>A repeated suspend, then a repeated unsuspend, succeed every time.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task SuspendAndUnsuspend_AreIdempotent()
    {
        var (harness, account) = await WithAnAccountAsync();

        await ProvisioningContract.AssertSuspendIsIdempotentAsync(harness.Plugin,
            new PanelSuspendContext(account.Server, account.Service, "Overdue"));
        ((FakePleskServer)harness.Handler).IsDisabled(PleskHarness.Login).Should().BeTrue();
        await ProvisioningContract.AssertUnsuspendIsIdempotentAsync(harness.Plugin, account);
        ((FakePleskServer)harness.Handler).IsDisabled(PleskHarness.Login).Should().BeFalse();
    }

    /// <summary>A repeated change of package or password succeeds every time.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task ChangePackageAndChangePassword_AreIdempotent()
    {
        var (harness, account) = await WithAnAccountAsync();

        await ProvisioningContract.AssertChangePackageIsIdempotentAsync(
            harness.Plugin, new PanelChangePackageContext(account.Server, account.Service,
                new PanelPackage(FakePleskServer.PlanName)));
        await ProvisioningContract.AssertChangePasswordIsIdempotentAsync(
            harness.Plugin, new PanelChangePasswordContext(account.Server, account.Service, "N3w&pass"));
    }

    /// <summary>
    /// A repeated terminate succeeds every time: once the account is gone, a repeat is already applied, never
    /// not found.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Terminate_IsIdempotent()
    {
        var (harness, account) = await WithAnAccountAsync();

        await ProvisioningContract.AssertTerminateIsIdempotentAsync(harness.Plugin,
            new PanelTerminateContext(account.Server, account.Service, "Cancelled"));

        ((FakePleskServer)harness.Handler).HasCustomer(PleskHarness.Login).Should().BeFalse();
    }

    /// <summary>
    /// An account Plesk does not hold is not found by every operation that can say so, and no call
    /// throws.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task UnknownAccount_IsNotFound()
    {
        var harness = new PleskHarness(new FakePleskServer());
        var unknown = new PanelAccountContext(Server(), new PanelService(7, "nobody"));

        await ProvisioningContract.AssertUnknownAccountIsNotFoundAsync(harness.Plugin, unknown,
            new PanelPackage(FakePleskServer.PlanName));
    }

    /// <summary>
    /// The connection test answers for a good key, a wrong key and a server that cannot be reached, and never
    /// throws.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task TestConnection_Answers_WhateverTheServerDoes()
    {
        var good = new PleskHarness(new FakePleskServer());
        var wrongKey = new PleskHarness(new FakePleskServer());
        var script = new ScriptedPleskHandler();
        script.EnqueueFailure(new HttpRequestException("refused"));
        var down = new PleskHarness(script);

        var connected = await ProvisioningContract.AssertTestConnectionAnswersAsync(good.Plugin,
            new PanelTestConnectionContext(Server()));
        var refused = await ProvisioningContract.AssertTestConnectionAnswersAsync(wrongKey.Plugin,
            new PanelTestConnectionContext(PleskHarness.Server("not-the-key")));
        var unreachable = await ProvisioningContract.AssertTestConnectionAnswersAsync(down.Plugin,
            new PanelTestConnectionContext(Server()));

        connected.Outcome.Should().Be(PanelConnectionOutcome.Connected);
        refused.Outcome.Should().Be(PanelConnectionOutcome.AuthenticationFailed);
        unreachable.Outcome.Should().Be(PanelConnectionOutcome.Unreachable);
    }

    /// <summary>No printed form of a context or a result shows the key, the password or the sign-in link.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Secrets_AreHidden_InEveryContextAndResult()
    {
        var harness = new PleskHarness(new FakePleskServer());
        var context = Create();

        var result = await harness.Plugin.CreateAccountAsync(context, CancellationToken.None);
        var sso = await harness.Plugin.CreateSsoLinkAsync(new PanelSsoContext(Server(), new PanelService(7,
            PleskHarness.Login), "203.0.113.50"), CancellationToken.None);

        ProvisioningContract.AssertHidesSecrets(context, PleskHarness.Password, FakePleskServer.ValidKey);
        ProvisioningContract.AssertHidesSecrets(result, PleskHarness.Password, FakePleskServer.ValidKey);
        ProvisioningContract.AssertHidesSecrets(sso, "fake-session");
        harness.Logger.Messages.Should().NotContain(m => m.Contains(PleskHarness.Password)
            || m.Contains(FakePleskServer.ValidKey));
    }

    /// <summary>The package listing is well formed: named once each, with no negative limit.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Packages_AreWellFormed()
    {
        var harness = new PleskHarness(new FakePleskServer());

        var packages = await ProvisioningContract.AssertPackagesAreWellFormedAsync(harness.Plugin, Server());

        packages.Should().HaveCount(3);
    }
}
