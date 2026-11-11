using System.Xml.Linq;
using Hostpanel.Sdk.Plugins.Provisioning;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Application;

/// <summary>
/// Every value that goes into a packet is escaped as XML data, never spliced in: after a round trip through an XML
/// parser the user name, domain, plan, filter values and session login are exactly what was sent. One theory per
/// operation, each run with markup characters in the value.
/// </summary>
public sealed class PleskPacketEscapingTests
{
    /// <summary>Gets the values every escaping theory runs with: each has an XML markup character in it.</summary>
    public static TheoryData<string> MarkupValues { get; } = new()
    {
        "a<b",
        "a&b",
        "a\"b",
        "<x a=\"1\"/>&amp;",
    };

    /// <summary>Builds the account of a service whose reference is a value.</summary>
    /// <param name="reference">The provisioning reference.</param>
    /// <returns>The server and the service.</returns>
    private static PanelAccountContext AccountWith(string reference)
    {
        return new PanelAccountContext(PleskHarness.Server(), new PanelService(7, reference));
    }

    /// <summary>
    /// A create writes the user name, the domain and the plan as data in the customer and subscription
    /// packets.
    /// </summary>
    /// <param name="value">A value with XML markup characters in it, from <see cref="MarkupValues"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(MarkupValues))]
    public async Task Create_EscapesTheUserNameTheDomainAndThePlan(string value)
    {
        var harness = PleskHarness.Scripted(PleskReplies.IpList, PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);

        await harness.Plugin.CreateAccountAsync(
            PleskHarness.Create() with { Username = value, DomainName = value,
                Package = new PanelPackage(value) }, CancellationToken.None);

        var customer = XElement.Parse(harness.Handler.Requests[1].Body);
        var webspace = XElement.Parse(harness.Handler.Requests[2].Body);
        customer.Descendants("login").Single().Value.Should().Be(value);
        webspace.Descendants("name").First().Value.Should().Be(value);
        webspace.Descendants("owner-login").Single().Value.Should().Be(value);
        webspace.Descendants("plan-name").Single().Value.Should().Be(value);
    }

    /// <summary>A suspend writes the login as data in the filter.</summary>
    /// <param name="value">A value with XML markup characters in it, from <see cref="MarkupValues"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(MarkupValues))]
    public async Task Suspend_EscapesTheLogin(string value)
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk);
        var account = AccountWith(value);

        await harness.Plugin.SuspendAccountAsync(new PanelSuspendContext(account.Server, account.Service, "Overdue"),
            CancellationToken.None);

        XElement.Parse(harness.Handler.Requests.Single().Body).Descendants("login").Single().Value.Should().Be(value);
    }

    /// <summary>
    /// A package change writes the plan name and the login as data in the plan filter and the
    /// switch.
    /// </summary>
    /// <param name="value">A value with XML markup characters in it, from <see cref="MarkupValues"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(MarkupValues))]
    public async Task ChangePackage_EscapesThePlanNameAndTheLogin(string value)
    {
        var harness = PleskHarness.Scripted(PleskReplies.PlanFound, PleskReplies.SubscriptionOk);
        var account = AccountWith(value);

        await harness.Plugin.ChangePackageAsync(new PanelChangePackageContext(account.Server, account.Service,
            new PanelPackage(value)), CancellationToken.None);

        XElement.Parse(harness.Handler.Requests[0].Body).Descendants("name").Single().Value.Should().Be(value);
        XElement.Parse(harness.Handler.Requests[1].Body).Descendants("owner-login").Single().Value.Should().Be(value);
    }

    /// <summary>A password change writes the login and the new password as data in both packets.</summary>
    /// <param name="value">A value with XML markup characters in it, from <see cref="MarkupValues"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(MarkupValues))]
    public async Task ChangePassword_EscapesTheLoginAndThePassword(string value)
    {
        var harness = PleskHarness.Scripted(PleskReplies.CustomerOk, PleskReplies.SubscriptionOk);
        var account = AccountWith(value);

        await harness.Plugin.ChangePasswordAsync(new PanelChangePasswordContext(account.Server, account.Service,
            value), CancellationToken.None);

        var customer = XElement.Parse(harness.Handler.Requests[0].Body);
        var webspace = XElement.Parse(harness.Handler.Requests[1].Body);
        customer.Descendants("login").Single().Value.Should().Be(value);
        customer.Descendants("passwd").Single().Value.Should().Be(value);
        webspace.Descendants("owner-login").Single().Value.Should().Be(value);
        webspace.Descendants("value").Single().Value.Should().Be(value);
    }

    /// <summary>A single sign-on writes the login as data in the session packet.</summary>
    /// <param name="value">A value with XML markup characters in it, from <see cref="MarkupValues"/>.</param>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Theory]
    [MemberData(nameof(MarkupValues))]
    public async Task SingleSignOn_EscapesTheLogin(string value)
    {
        var harness = PleskHarness.Scripted(PleskReplies.SessionOpened);
        var account = AccountWith(value);

        await harness.Plugin.CreateSsoLinkAsync(new PanelSsoContext(account.Server, account.Service, "203.0.113.50"),
            CancellationToken.None);

        XElement.Parse(harness.Handler.Requests.Single().Body).Descendants("login").Single().Value.Should().Be(value);
    }
}
