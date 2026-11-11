using Hostpanel.Sdk.Plugins.Enums;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the create of <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/> against a
/// scripted Plesk server: the packets it sends, its retry-safe answers (account already there), the clean-up of a
/// half-made account and what it keeps out of its logs. The reply bodies are the shapes a Plesk 18.0.82 server answered with.
/// </summary>
public sealed class PleskCreateAccountTests
{
    /// <summary>The addresses of a Plesk node with no shared address at all.</summary>
    private const string NoAddresses = "<packet><ip><get><result><status>ok</status><addresses/></result></get></ip></packet>";

    /// <summary>A fresh create adds the customer, then the subscription on the package's plan, all to the XML API path on the transport.</summary>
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
    /// An address staff entered that Plesk does not hold (a public address in front of NAT) is not used; the first shared
    /// address Plesk lists hosts the subscription instead.
    /// </summary>
    /// <param name="serverIp">The address on the server row.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData("203.0.113.10")]
    public async Task Create_UsesTheFirstSharedIp_WhenPleskDoesNotHoldTheServersAddress(string? serverIp)
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(PleskHarness.Server(ipAddress: serverIp)), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Handler.Requests[2].Body.Should().Contain("<ip_address>10.0.0.6</ip_address>");
    }

    /// <summary>A node that lists no address cannot host the subscription: the create is refused before any customer is made.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefused_WhenPleskListsNoAddress()
    {
        var harness = PleskHarness.Scripted(NoAddresses);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        harness.Handler.Requests.Should().ContainSingle();
    }

    /// <summary>A retry that meets a complete account reports it with its subscription's domain, for the host to adopt or refuse.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ReportsAlreadyApplied_WhenTheAccountIsAlreadyComplete()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists, PleskReplies.ActiveCustomer, PleskReplies.ExistingSubscription);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        result.ProvisioningRef.Should().Be("testuser");
        result.ExistingDomain.Should().Be("example.com");
        harness.Handler.Requests.Should().HaveCount(4);
    }

    /// <summary>
    /// A customer that already holds the username but has no subscription is reported with no domain, and nothing is added
    /// to it: it may be a stranger's, and building on it would hand them the client's site.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_NeverBuildsOnAnExistingCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists, PleskReplies.ActiveCustomer, PleskReplies.NoSubscription);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.AlreadyApplied);
        result.ExistingDomain.Should().BeNull();
        harness.Handler.Requests.Should().NotContain(r => r.Body.Contains("<webspace><add>") || r.Body.Contains("<del>"));
    }

    /// <summary>A refused customer that does not exist afterwards is a refusal, not an adoption.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_IsRefused_WhenTheCustomerCannotBeCreated()
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.AlreadyExists, PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        result.ProvisioningRef.Should().BeNull();
    }

    /// <summary>
    /// A positively refused subscription removes the customer this call made, so nothing is left on the panel, and Plesk's
    /// "exists" code for a prohibited domain is not read as an existing account.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_RemovesTheNewCustomer_WhenTheSubscriptionIsRefused()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.ProhibitedDomain, PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.PlanFound);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.Other);
        harness.Handler.Requests[4].Body.Should().Contain("<customer><del>").And.Contain("<login>testuser</login>");
    }

    /// <summary>A subscription refused because the plan does not exist is refused as an unknown package.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_ExplainsAnUnknownPlan()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.ProhibitedDomain, PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.NoSuchPlan);

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.PackageUnknown);
    }

    /// <summary>
    /// A subscription whose answer was lost is not a refusal: the call throws so the host retries, and the customer is kept
    /// because the subscription may well exist and the retry finds it.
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
    public async Task Create_IsRefusedWithAccessDenied_WhenTheServerHasNoKey()
    {
        var harness = PleskHarness.Scripted();

        var result = await harness.Plugin.CreateAccountAsync(PleskHarness.Create(PleskHarness.Server(key: null)), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Reason.Should().Be(PanelRefusalReason.AccessDenied);
        harness.Handler.Requests.Should().BeEmpty();
    }

    /// <summary>No log line repeats the panel's error text, the order's domain or a password.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Create_Logs_NeverCarryThePanelTextTheDomainOrThePassword()
    {
        var harness = PleskHarness.Scripted(
            PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.ProhibitedDomain, PleskReplies.NoSubscription, PleskReplies.CustomerOk, PleskReplies.PlanFound);

        await harness.Plugin.CreateAccountAsync(PleskHarness.Create(), CancellationToken.None);

        harness.Logger.Messages.Should().NotBeEmpty();
        harness.Logger.Messages.Should().NotContain(m =>
            m.Contains("Incorrect name") || m.Contains("example.com") || m.Contains(PleskHarness.Password) || m.Contains(PleskHarness.Key));
    }
}
