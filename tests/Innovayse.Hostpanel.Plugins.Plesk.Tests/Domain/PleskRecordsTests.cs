using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Domain;

/// <summary>Tests for the small Domain types: what their printed form hides, and what a lookup says.</summary>
public sealed class PleskRecordsTests
{
    /// <summary>
    /// The printed form of a connection never shows the key, which would otherwise reach a log or an exception
    /// message.
    /// </summary>
    [Fact]
    public void Connection_PrintsWithoutTheKey()
    {
        var connection = new PleskConnection(
            "https://plesk.example.com:8443", "super-secret-key", PleskHarness.Server());
        var text = connection.ToString();

        text.Should().Contain("https://plesk.example.com:8443").And.NotContain("super-secret-key");
    }

    /// <summary>The printed form of a new subscription never shows the system user's password.</summary>
    [Fact]
    public void NewSubscription_PrintsWithoutThePassword()
    {
        var text = new PleskNewSubscription("owner", "example.com", "10.0.0.5", "Plan", "owner", "super-secret-pass")
            .ToString();

        text.Should().Contain("owner").And.Contain("Plan").And.NotContain("super-secret-pass");
    }

    /// <summary>A found lookup carries its object, and the two empty answers carry none and differ.</summary>
    [Fact]
    public void Lookup_TellsFoundAbsentAndUnknownApart()
    {
        var found = PleskLookup<string>.Found("guid");

        found.Outcome.Should().Be(PleskLookupOutcome.Found);
        found.Value.Should().Be("guid");
        PleskLookup<string>.NotFound.Outcome.Should().Be(PleskLookupOutcome.NotFound);
        PleskLookup<string>.NotFound.Value.Should().BeNull();
        PleskLookup<string>.Unknown.Outcome.Should().Be(PleskLookupOutcome.Unknown);
        PleskLookup<string>.Unknown.Value.Should().BeNull();
    }

    /// <summary>The client says whether a status is a refused key; every other exception is not one, and carries a
    /// fixed sentence.</summary>
    [Fact]
    public void ApiException_CarriesWhatTheClientDecided()
    {
        PleskApiException.Status(403, true).IsAuthenticationRefusal.Should().BeTrue();
        PleskApiException.Status(403, true).HttpStatus.Should().Be(403);
        PleskApiException.Status(502, false).IsAuthenticationRefusal.Should().BeFalse();
        PleskApiException.TooLarge().IsAuthenticationRefusal.Should().BeFalse();
        PleskApiException.Unreachable().IsAuthenticationRefusal.Should().BeFalse();
        PleskApiException.NotAReply().HttpStatus.Should().BeNull();
        PleskApiException.Undecided().Message.Should().NotBeNullOrWhiteSpace();
    }

    /// <summary>The numbers of the customer status are the ones the Plesk XML API uses.</summary>
    [Fact]
    public void CustomerStatus_KeepsPleskNumbers()
    {
        ((int)PleskCustomerStatus.Active).Should().Be(0);
        ((int)PleskCustomerStatus.DisabledByAdmin).Should().Be(16);
    }

    /// <summary>The printed form of a new customer shows neither the password nor the client's name and address.</summary>
    [Fact]
    public void NewCustomer_PrintsWithoutThePasswordTheNameOrTheAddress()
    {
        var text = new PleskNewCustomer("owner", "super-secret-pass", "A Client", "client@example.com").ToString();

        text.Should().Contain("owner")
            .And.NotContain("super-secret-pass")
            .And.NotContain("A Client")
            .And.NotContain("client@example.com");
    }
}
