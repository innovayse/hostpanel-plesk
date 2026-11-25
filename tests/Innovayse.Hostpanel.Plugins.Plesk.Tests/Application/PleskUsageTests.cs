using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the usage of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/> against a
/// scripted Plesk server: the datasets it asks for, how the disk and traffic figures and their quotas are read, and that
/// a read it cannot settle throws instead of reporting nothing.
/// </summary>
public sealed class PleskUsageTests
{
    /// <summary>The moment the plugin's clock reads: the middle of November.</summary>
    private static readonly DateTimeOffset Now = new(2026, 11, 14, 9, 30, 0, TimeSpan.Zero);

    /// <summary>The disk in use is the sum of what Plesk itemises, its quota is read, and an unlimited quota is none.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_ReportsTheDiskAndTheTrafficOfTheMonth()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.SubscriptionUsage, PleskReplies.SubscriptionTraffic);

        var result = await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Usage.Should().Be(new PanelUsage(7, 1000, 20, null, Now));
    }

    /// <summary>
    /// The first request selects the owner's subscriptions with the disk usage and limits datasets, and the second asks
    /// for the traffic of that subscription since the first day of the month.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_AsksForTheDatasetsAndTheTrafficSinceTheStartOfTheMonth()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.SubscriptionUsage, PleskReplies.SubscriptionTraffic);

        await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        harness.Handler.Requests.Should().HaveCount(2);
        harness.Handler.Requests[0].Body.Should().Contain("<webspace><get>")
            .And.Contain("<owner-login>testuser</owner-login>")
            .And.Contain("<dataset><disk_usage /><limits /></dataset>");
        harness.Handler.Requests[1].Body.Should().Contain("<get_traffic>")
            .And.Contain("<id>3</id>")
            .And.Contain("<since_date>2026-11-01</since_date>");
    }

    /// <summary>A subscription with a traffic quota and no disk figures reports the quota and no disk.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_ReportsTheTrafficQuota_AndNoDisk_WhenPleskItemisesNone()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.SubscriptionUsageWithTrafficQuota,
            PleskReplies.NoTraffic);

        var result = await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        result.Usage.Should().Be(new PanelUsage(null, null, 0, 5000, Now));
    }

    /// <summary>With more than one subscription the figures are those of the primary one, the lowest id.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_ReadsThePrimarySubscription_WhenTheCustomerOwnsMore()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.TwoSubscriptions, PleskReplies.NoTraffic);

        await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        harness.Handler.Requests[1].Body.Should().Contain("<id>3</id>").And.NotContain("<id>8</id>");
    }

    /// <summary>A customer Plesk positively holds no subscription for has no usage to report.</summary>
    /// <param name="reply">Plesk's answer.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(PleskReplies.NoSubscription)]
    [InlineData(PleskReplies.NoSuchCustomer)]
    public async Task Usage_IsNotFound_WhenPleskHoldsNoSubscription(string reply)
    {
        var harness = PleskHarness.ScriptedAt(Now, reply);

        var result = await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A refused subscription read is unknown, not "no usage": the call throws so the host asks again.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_Throws_WhenPleskRefusesTheSubscriptionRead()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A refused traffic read throws too, instead of reporting the disk with a traffic of nothing.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_Throws_WhenPleskRefusesTheTrafficRead()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.SubscriptionUsage, PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A server with no saved key is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_IsRefused_AndSendsNothing_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.ScriptedAt(Now);

        var result = await harness.Plugin.GetUsageAsync(PleskHarness.Account(key: null), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The quotas of mailboxes, databases and domains are read from the limits dataset already asked for; an unlimited
    /// one is absent, and no count in use is reported, since Plesk gives none in that answer.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Usage_ReportsTheMailboxDatabaseAndDomainQuotas_AndNoCountInUse()
    {
        var harness = PleskHarness.ScriptedAt(Now, PleskReplies.SubscriptionUsageWithCounts, PleskReplies.NoTraffic);

        var result = await harness.Plugin.GetUsageAsync(PleskHarness.Account(), CancellationToken.None);

        result.Usage.Should().Be(new PanelUsage(3, null, 0, null, Now)
        {
            MailboxesLimit = 10,
            DomainsLimit = 4,
        });
    }
}
