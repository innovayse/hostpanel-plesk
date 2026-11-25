using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the account listing of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>
/// against a scripted Plesk server: the request, the order and the cursor of the pages, the figures of each account and
/// the refusals.
/// </summary>
public sealed class PleskListAccountsTests
{
    /// <summary>The panel address of the default server.</summary>
    private const string PanelUrl = "https://plesk.example.com:8443";

    /// <summary>Asks for a page of the default server.</summary>
    /// <param name="harness">The harness.</param>
    /// <param name="cursor">The cursor of the page, or null for the first.</param>
    /// <returns>The answer.</returns>
    private static Task<PanelAccountListResult> ListAsync(PleskHarness harness, string? cursor = null)
    {
        return harness.Plugin.ListAccountsAsync(new PanelListAccountsContext(PleskHarness.Server(), cursor),
            CancellationToken.None);
    }

    /// <summary>The listing selects every subscription with an empty filter and the general information only.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_AsksForEverySubscriptionWithTheGeneralInformation()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SubscriptionList);

        await ListAsync(harness);

        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Contain("<webspace><get><filter /><dataset><gen_info /></dataset></get></webspace>");
    }

    /// <summary>
    /// The accounts come by ascending subscription id whatever order Plesk answers in, each with the customer's login
    /// as the reference, its domain, its status and the panel address.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_ReturnsTheAccountsByAscendingId()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SubscriptionList);

        var result = await ListAsync(harness);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.NextCursor.Should().BeNull();
        result.Accounts.Should().Equal(
            new PanelAccount("first", "first.example.com", PanelAccountStatus.Active, null, PanelUrl),
            new PanelAccount("second", "second.example.com", PanelAccountStatus.Suspended, null, PanelUrl),
            new PanelAccount("third", "third.example.com", PanelAccountStatus.Active, null, PanelUrl));
    }

    /// <summary>A server with no subscription lists an empty last page.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_ReturnsAnEmptyPage_WhenTheServerHoldsNoSubscription()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSubscriptionAtAll);

        var result = await ListAsync(harness);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Accounts.Should().BeEmpty();
        result.NextCursor.Should().BeNull();
    }

    /// <summary>
    /// A page past the page size carries the last id as the cursor, and the page after it starts above that id and
    /// ends the list.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_PagesByTheLastId()
    {
        const int pageSize = 100;
        var results = string.Concat(Enumerable.Range(1, pageSize + 1).Select(id =>
            $"<result><status>ok</status><id>{id}</id><data><gen_info><name>d{id}.example.com</name><status>0</status>" +
            $"<owner-login>u{id}</owner-login></gen_info></data></result>"));
        var reply = $"<packet><webspace><get>{results}</get></webspace></packet>";
        var harness = PleskHarness.Scripted(reply, reply);

        var first = await ListAsync(harness);
        var second = await ListAsync(harness, first.NextCursor);

        first.Accounts.Should().HaveCount(pageSize);
        first.NextCursor.Should().Be("100");
        second.Accounts.Should().ContainSingle().Which.ProvisioningRef.Should().Be("u101");
        second.NextCursor.Should().BeNull();
    }

    /// <summary>A cursor this plugin never returned is refused, and nothing is sent.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("abc")]
    [InlineData("-5")]
    [InlineData("1.5")]
    public async Task List_IsRefused_WhenTheCursorIsNotOneOfThePlugin(string cursor)
    {
        var harness = PleskHarness.Scripted();

        var result = await ListAsync(harness, cursor);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A refused read throws, so the host never reconciles against a list it could not read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_Throws_WhenPleskRefusesTheRead()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);

        var act = () => ListAsync(harness);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A subscription whose owner Plesk does not say makes the whole list unreadable.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_Throws_WhenASubscriptionHasNoOwner()
    {
        var harness = PleskHarness.Scripted(PleskReplies.ExistingSubscription);

        var act = () => ListAsync(harness);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>One refused result fails the reply, so a list read in part is never taken for the whole.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_Throws_WhenOneResultIsRefused()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SubscriptionList.Replace(
            "</get>",
            "<result><status>error</status><errcode>2204</errcode><errtext>x</errtext></result></get>",
            StringComparison.Ordinal));

        var act = () => ListAsync(harness);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>A server with no saved key is refused and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_IsRefused_AndSendsNothing_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.ListAccountsAsync(
            new PanelListAccountsContext(PleskHarness.Server(key: null), null), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>
    /// The SDK's completeness check lists every page of a server and finds each account once, using only the cursor the
    /// plugin returned.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_PassesTheSdkCompletenessCheck()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SubscriptionList);

        var accounts = await ProvisioningContract.AssertListAccountsIsCompleteAsync(harness.Plugin,
            PleskHarness.Server());

        accounts.Should().HaveCount(3);
    }

    /// <summary>The reseller level is refused and nothing is sent: only ordinary accounts are listed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_IsRefused_AndSendsNothing_ForTheResellerLevel()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.ListAccountsAsync(
            new PanelListAccountsContext(PleskHarness.Server(), null) { Level = PanelAccountLevel.Reseller },
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>The user level lists the ordinary accounts, like no level.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task List_ListsTheAccounts_ForTheUserLevel()
    {
        var harness = PleskHarness.Scripted(PleskReplies.SubscriptionList);

        var result = await harness.Plugin.ListAccountsAsync(
            new PanelListAccountsContext(PleskHarness.Server(), null) { Level = PanelAccountLevel.User },
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Accounts.Should().HaveCount(3);
    }
}
