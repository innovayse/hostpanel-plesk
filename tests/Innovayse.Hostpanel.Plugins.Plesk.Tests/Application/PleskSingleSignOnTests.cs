using Hostpanel.Sdk.Plugins.Enums;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Tests for the single sign-on link of
/// <see cref="Innovayse.Hostpanel.Plugins.Plesk.Application.PleskProvisioningProvider"/>
/// against a scripted Plesk server: the session is bound to the browser's address, and no link is issued without one.
/// </summary>
public sealed class PleskSingleSignOnTests
{
    /// <summary>A session Plesk opened.</summary>
    private const string Session =
        """<packet><server><create_session><result><status>ok</status><id>ec2c87d14b1b811929a463be165a9eba</id>""" +
            """</result></create_session></server></packet>""";

    /// <summary>A session Plesk accepted but gave no id for.</summary>
    private const string SessionWithoutId =
        """<packet><server><create_session><result><status>ok</status><id/></result></create_session></server>""" +
            """</packet>""";

    /// <summary>Builds a link request of the default account.</summary>
    /// <param name="callerIp">The browser's address.</param>
    /// <param name="targetPath">The panel page the link should open on, or null.</param>
    /// <returns>The context.</returns>
    private static PanelSsoContext Context(string? callerIp, string? targetPath = null)
    {
        var account = PleskHarness.Account();
        return new PanelSsoContext(account.Server, account.Service, callerIp) { TargetPath = targetPath };
    }

    /// <summary>
    /// Single sign-on opens a session bound to the caller's address (base64, as Plesk wants it) and returns
    /// the panel's session entry link.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_OpensASessionForTheCallersAddress()
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Url.Should().Be("https://plesk.example.com:8443/enterprise/" +
            "rsession_init.php?PLESKSESSID=ec2c87d14b1b811929a463be165a9eba");
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Contain("<create_session><login>testuser</login>")
            .And.Contain($"<user_ip>{Convert.ToBase64String("203.0.113.50"u8.ToArray())}</user_ip>");
    }

    /// <summary>
    /// An IPv4 caller seen through a dual-stack listener (<c>::ffff:a.b.c.d</c>) is bound as the IPv4 address
    /// Plesk will see.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_BindsAnIpv4MappedAddressAsIpv4()
    {
        var harness = PleskHarness.Scripted(Session);

        await harness.Plugin.CreateSsoLinkAsync(Context("::ffff:203.0.113.50"), CancellationToken.None);

        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should()
            .Contain($"<user_ip>{Convert.ToBase64String("203.0.113.50"u8.ToArray())}</user_ip>");
    }

    /// <summary>A private address still gets a link, with a warning, since a private network is legitimate.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsIssuedForAPrivateAddress_WithAWarning()
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("192.168.1.20"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        harness.Logger.Messages.Should().Contain(m => m.Contains("private address"));
    }

    /// <summary>
    /// Without a browser's address (none, not an address, or loopback: an unresolved proxy) no link is issued and no
    /// session is opened, since it could not be used. The account is still looked up, so a missing one is not found.
    /// </summary>
    /// <param name="callerIp">The missing address.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("not-an-address")]
    [InlineData("127.0.0.1")]
    [InlineData("::1")]
    public async Task Link_IsRefused_WhenTheCallersAddressIsUnusable(string? callerIp)
    {
        var harness = PleskHarness.Scripted(PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context(callerIp), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Url.Should().BeNull();
        harness.Handler.Requests.Should().ContainSingle().Which.Body.Should().Contain("<customer><get>");
    }

    /// <summary>An unusable address for an account Plesk does not hold is still not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsNotFound_WhenTheAccountIsGone_EvenWithoutAnAddress()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context(null), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>A refused session for a customer that exists is a refusal, never a link without a session id.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsRefused_WhenPleskRefusesTheSession()
    {
        var harness = PleskHarness.Scripted(PleskReplies.OtherRefusal, PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        harness.Handler.Requests[0].Body.Should().Contain("<create_session>");
    }

    /// <summary>A refused session for a customer Plesk does not hold is not found.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsNotFound_WhenPleskHoldsNoSuchCustomer()
    {
        var harness = PleskHarness.Scripted(PleskReplies.NoSuchCustomer, PleskReplies.NoSuchCustomer);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.NotFound);
    }

    /// <summary>An accepted session with no id is a refusal, never a link with an empty session.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsRefused_WhenPleskAnswersWithoutASessionId()
    {
        var harness = PleskHarness.Scripted(SessionWithoutId, PleskReplies.ActiveCustomer);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Refused);
        result.Url.Should().BeNull();
    }

    /// <summary>The printed form of a result never shows the sign-in link, which is a credential.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_IsMaskedWhenPrinted()
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        ProvisioningContract.AssertHidesSecrets(result, "ec2c87d14b1b811929a463be165a9eba");
    }

    /// <summary>
    /// A target path is passed to the session entry page as the page to open, percent encoded so it stays one
    /// parameter.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_OpensOnTheTargetPath()
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(
            Context("203.0.113.50", "/smb/web/overview?a=1&b=2"), CancellationToken.None);

        result.Url.Should().Be("https://plesk.example.com:8443/enterprise/" +
            "rsession_init.php?PLESKSESSID=ec2c87d14b1b811929a463be165a9eba" +
            "&success_redirect_url=%2Fsmb%2Fweb%2Foverview%3Fa%3D1%26b%3D2");
    }

    /// <summary>With no target path the link is the plain session entry link, as before.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Link_HasNoRedirect_WhenNoTargetPathIsGiven()
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50"), CancellationToken.None);

        result.Url.Should().NotContain("success_redirect_url");
    }

    /// <summary>
    /// A target that is not a path inside the panel is ignored, as the SDK asks: the link opens the landing page and
    /// the target never reaches Plesk or the browser.
    /// </summary>
    /// <param name="target">The refused target.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [InlineData("https://evil.example.com/")]
    [InlineData("//evil.example.com")]
    [InlineData("/../etc")]
    [InlineData("smb/web")]
    public async Task Link_OpensTheLandingPage_WhenTheTargetIsNotAPanelPath(string target)
    {
        var harness = PleskHarness.Scripted(Session);

        var result = await harness.Plugin.CreateSsoLinkAsync(Context("203.0.113.50", target), CancellationToken.None);

        result.Outcome.Should().Be(PanelOperationOutcome.Succeeded);
        result.Url.Should().NotContain("success_redirect_url").And.NotContain("evil");
        harness.Logger.Messages.Should().Contain(m => m.Contains("ignored a target path"));
    }
}
