using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the create of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>
/// against a scripted Plesk server: the packets it sends, its retry-safe answers (account already there), the clean-up
/// of a half-made account and what it keeps out of its logs. The reply bodies are the shapes a Plesk 18.0.82 server
/// answered with.
/// </summary>
public sealed class PleskCreateAccountTests
{
    /// <summary>
    /// A fresh create adds the customer, then the subscription on the package's plan, all to the XML API path
    /// on the transport.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_AddsTheCustomerThenTheSubscription()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.ProvisioningRef.Should().Be("testuser");
        result.ControlPanelUrl.Should().Be("https://plesk.example.com:8443");
        harness.Transport.ClientsCreated.Should().Be(3, "every request goes through the host's transport");
        harness.Handler.Requests.Should().HaveCount(3).And.OnlyContain(r =>
            r.Method == HttpMethod.Post
            && r.Path == "/enterprise/control/agent.php"
            && r.Authority == "plesk.example.com:8443"
            && r.Key == PleskHarness.Key);
        harness.Handler.Requests[1].Body.Should().Contain("<customer><add>").And.Contain("<login>testuser</login>");
        harness.Handler.Requests[2].Body.Should().Contain("<webspace><add>")
            .And.Contain("<owner-login>testuser</owner-login>")
            .And.Contain("<ip_address>10.0.0.5</ip_address>")
            .And.Contain("<plan-name>Default Domain</plan-name>");
    }

    /// <summary>A password with XML characters is escaped, not spliced into the packet.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_EscapesXmlCharactersInThePassword()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        harness.Handler.Requests[1].Body.Should().Contain("<passwd>pass&lt;123&gt;&amp;</passwd>");
    }

    /// <summary>
    /// An address staff entered that Plesk does not hold (a public address in front of NAT) is not used; the first
    /// shared address Plesk lists hosts the subscription instead.
    /// </summary>
    /// <param name="serverIp">The address on the server row.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("203.0.113.10")]
    public async Task Create_UsesTheFirstSharedIp_WhenPleskDoesNotHoldTheServersAddress(string? serverIp)
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        var result = await harness.Plugin.CreateAccountAsync(
            PleskHarness.Create(PleskHarness.Server(ipAddress: serverIp)), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests[2].Body.Should().Contain("<ip_address>10.0.0.6</ip_address>");
    }

    /// <summary>
    /// A node that lists no address cannot host the subscription: the create is refused before any customer is
    /// made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefused_WhenPleskListsNoAddress()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoAddresses);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>
    /// A retry that meets a complete account reports it with its subscription's domain, for the host to adopt
    /// or refuse.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ReportsAlreadyApplied_WhenTheAccountIsAlreadyComplete()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists,
            PleskReplies.ActiveCustomer, PleskReplies.ExistingSubscription);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        result.ProvisioningRef.Should().Be("testuser");
        result.ExistingDomain.Should().Be("example.com");
        harness.Handler.Requests.Should().HaveCount(4);
    }

    /// <summary>
    /// A customer that already holds the username but has no subscription is reported with no domain, and nothing is
    /// added to it: it may be a stranger's, and building on it would hand them the client's site.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_NeverBuildsOnAnExistingCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists,
            PleskReplies.ActiveCustomer, PleskReplies.NoSubscription);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        result.ExistingDomain.Should().BeNull();
        harness.Handler.Requests.Should().NotContain(r => r.Body.Contains("<webspace><add>")
            || r.Body.Contains("<del>"));
    }

    /// <summary>A refused customer that does not exist afterwards is a refusal, not an adoption.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefused_WhenTheCustomerCannotBeCreated()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists,
            PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        result.ProvisioningRef.Should().BeNull();
    }

    /// <summary>
    /// A positively refused subscription removes the customer this call made, so nothing is left on the panel, and
    /// Plesk's "exists" code for a prohibited domain is not read as an existing account: it is a refused domain.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RemovesTheNewCustomer_WhenTheSubscriptionIsRefusedForItsDomain()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.ProhibitedDomain, PleskReplies.NoSubscription,
            PleskReplies.CustomerOk);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.DomainInvalid);
        harness.Handler.Requests.Should().HaveCount(5);
        harness.Handler.Requests[4].Body.Should().Contain("<customer><del>").And.Contain("<login>testuser</login>");
    }

    /// <summary>A subscription refused because the plan does not exist is refused as an unknown package.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ExplainsAnUnknownPlan()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionPlanRefused,
            PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.NoSuchPlan);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.PackageUnknown);
    }

    /// <summary>A refusal the plugin has no explanation for, with a plan that exists, stays Other.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ReportsOther_WhenTheRefusalIsNotOneItCanExplain()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOtherRefused,
            PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.PlanFound);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Reason.Should().Be(PanelRefusalReason.Other);
    }

    /// <summary>
    /// A plan lookup that cannot be read after a refusal is not read as a missing plan: the reason stays
    /// Other.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ReportsOther_WhenThePlanLookupIsUnknown()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOtherRefused,
            PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.OtherRefusal);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Reason.Should().Be(PanelRefusalReason.Other);
    }

    /// <summary>
    /// A subscription lookup that cannot be read after a refusal never deletes the customer: it might own the
    /// subscription.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_NeverDeletesTheCustomer_WhenTheSubscriptionLookupIsUnknown()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk,
            PleskReplies.SubscriptionOtherRefused, PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().NotContain(r => r.Body.Contains("<del>"));
    }

    /// <summary>
    /// An address lookup Plesk refuses is unknown, not "no address": the create throws and nothing is
    /// made.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Throws_WhenTheAddressLookupIsUnknown()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>
    /// A customer lookup Plesk refuses after the customer could not be added is unknown: the create
    /// throws.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Throws_WhenTheExistingCustomerCannotBeRead()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists, PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>
    /// A subscription lookup Plesk refuses for an existing customer is unknown: the create throws, never
    /// reports "no domain".
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Throws_WhenTheExistingCustomersSubscriptionCannotBeRead()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists,
            PleskReplies.ActiveCustomer, PleskReplies.OtherRefusal);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
    }

    /// <summary>
    /// Sends a create whose values cannot all be sent, and asserts it is refused with a reason and without a
    /// request.
    /// </summary>
    /// <param name="context">The create.</param>
    /// <param name="reason">The reason expected.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    private static async Task AssertRefusedUnsentAsync(PanelCreateAccountContext context, PanelRefusalReason reason)
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.CreateAccountAsync(context, CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(reason);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>A control character in the user name never reaches the packet.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RefusesTheUserName_WhenItHoldsAControlCharacter()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create() with { Username = "bad\nuser" },
            PanelRefusalReason.UsernameInvalid);
    }

    /// <summary>
    /// A lone surrogate in the user name, which the packet writer cannot encode, never reaches the
    /// packet.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RefusesTheUserName_WhenItHoldsALoneSurrogate()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create() with { Username = "bad\uD800user" },
            PanelRefusalReason.UsernameInvalid);
    }

    /// <summary>A control character in the domain never reaches the packet.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RefusesTheDomain_WhenItHoldsAControlCharacter()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create() with { DomainName = "exam\u0001ple.com" },
            PanelRefusalReason.DomainInvalid);
    }

    /// <summary>A control character in the password never reaches the packet.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RejectsThePassword_WhenItHoldsAControlCharacter()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create() with { Password = "pa\0ss" },
            PanelRefusalReason.PasswordRejected);
    }

    /// <summary>A non-character in the package name never reaches the packet.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RefusesThePackage_WhenItHoldsANonCharacter()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create() with { Package = new PanelPackage("Plan\uFFFE") },
            PanelRefusalReason.PackageUnknown);
    }

    /// <summary>
    /// A key with a control character cannot be a header value: the server counts as not configured, so the
    /// create is refused unsent.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefusedAsOther_WhenTheKeyHoldsAControlCharacter()
    {
        await AssertRefusedUnsentAsync(PleskHarness.Create(PleskHarness.Server(key: "bad\nkey")),
            PanelRefusalReason.Other);
    }

    /// <summary>
    /// A subscription whose answer was lost is not a refusal: the call throws so the host retries, and the customer is
    /// kept because the subscription may well exist and the retry finds it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Throws_AndKeepsTheCustomer_WhenTheSubscriptionAnswerIsLost()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.BadGateway);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        harness.Handler.Requests.Should().NotContain(r => r.Body.Contains("<del>"));
    }

    /// <summary>A Plesk server that cannot be reached is an unfinished create, not a refusal.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Throws_WhenPleskCannotBeReached()
    {
        var script = new ScriptedPleskHandler();
        script.EnqueueFailure(new HttpRequestException("connection refused by 203.0.113.9"));
        var harness = new PleskHarness(script);

        var act = () => harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().NotContain("203.0.113.9");
    }

    /// <summary>A server with no saved key is refused without a single request.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefusedAsOther_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(PleskHarness.Server(key: null)),
            CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>No log line repeats the panel's error text, the order's domain or a password.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Logs_NeverCarryThePanelTextTheDomainOrThePassword()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.ProhibitedDomain, PleskReplies.NoSubscription,
            PleskReplies.CustomerOk);

        await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        harness.Logger.Messages.Should().NotBeEmpty();
        harness.Logger.Messages.Should().NotContain(m =>
            m.Contains("Incorrect name") || m.Contains("example.com") || m.Contains(PleskHarness.Password)
                || m.Contains(PleskHarness.Key));
    }

    /// <summary>
    /// A reseller create is refused and nothing is sent: the plugin has no reseller accounts, and an ordinary customer
    /// made in its place would be the wrong kind of account.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefused_AndSendsNothing_ForAResellerAccount()
    {
        await AssertRefusedUnsentAsync(
            PleskHarness.Create() with { Level = PanelAccountLevel.Reseller }, PanelRefusalReason.Other);
    }

    /// <summary>An explicit user level is an ordinary account, made like one with no level.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_MakesAnOrdinaryAccount_ForTheUserLevel()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);
        var context = PleskHarness.Create() with { Level = PanelAccountLevel.User };

        var result = await harness.Plugin.CreateAccountAsync(context, CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
    }
}
