using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Hostpanel.Sdk.Plugins.Results;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the package listing of
/// <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/> against a scripted Plesk
/// server: the request, the limits each plan reports, the limits that are left out, and the refusals.
/// </summary>
public sealed class PleskListPackagesTests
{
    /// <summary>Asks for the packages of the default server.</summary>
    /// <param name="harness">The harness.</param>
    /// <returns>The answer.</returns>
    private static Task<ValueResult<IReadOnlyList<PanelPackageDetails>, PanelRefusalReason>> ListAsync(
        PleskHarness harness)
    {
        return harness.Plugin.ListPackagesAsync(new PanelListPackagesContext(PleskHarness.Server()),
            CancellationToken.None);
    }

    /// <summary>The listing selects every plan with an empty filter and asks for no group of settings.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_AsksForEveryServicePlan()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanList);

        await ListAsync(harness);

        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Contain("<service-plan><get><filter /></get></service-plan>");
    }

    /// <summary>
    /// Each plan is listed in the order Plesk gives, with the quotas it sets in bytes and in counts; a quota that is
    /// unlimited, missing or not a number is absent, and so is the inode quota, which Plesk does not have.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_ReturnsEachPlanWithItsLimits_AndLeavesOutWhatIsNotLimited()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanList);

        var result = await ListAsync(harness);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value.Should().Equal(
            new PanelPackageDetails("Basic", 1073741824, 5368709120, null, 5, 2, 1),
            new PanelPackageDetails("Unlimited", null, null, null, null, null, null),
            new PanelPackageDetails("Bare", null, null, null, null, null, null));
    }

    /// <summary>A server with no plan has an empty list, not an absent operation.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_IsEmptyAndSucceeds_WhenTheServerHoldsNoPlan()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoPlans);

        var result = await ListAsync(harness);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Value.Should().BeEmpty();
    }

    /// <summary>A server with no saved key is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_IsRefused_AndSendsNothing_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.ListPackagesAsync(
            new PanelListPackagesContext(PleskHarness.Server(key: null)), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A refused read is unknown, not an empty list: the call throws so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_Throws_WhenPleskRefusesTheRead()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);

        var act = () => ListAsync(harness);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>The key and the panel's own text never reach the log.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_LogsNeitherTheKeyNorThePlanNames()
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanList);

        await ListAsync(harness);

        harness.Logger.Messages.Should().NotContain(m => m.Contains(PleskHarness.Key) || m.Contains("Basic"));
    }
}
