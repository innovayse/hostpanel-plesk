using System.Text;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Infrastructure;

/// <summary>
/// Tests for <see cref="PleskApiClient"/> on its own: a request that cannot be built never escapes as a format error
/// and never leaves, and a reply is read only up to the size cap, whether or not its length is announced.
/// </summary>
public sealed class PleskApiClientTests
{
    /// <summary>The connection every test sends to; its key cannot work anywhere.</summary>
    private static readonly PleskConnection Connection = new("https://plesk.example.com:8443", "key");

    /// <summary>Builds a client over a scripted server that has no reply, so any request that leaves is a failure of
    /// the test.</summary>
    /// <returns>The client, the server it sends to and the logger it writes to.</returns>
    private static (PleskApiClient Client, ScriptedPleskHandler Server, CapturingLogger<PleskApiClient> Logger) Build()
    {
        var server = new ScriptedPleskHandler();
        var logger = new CapturingLogger<PleskApiClient>();
        return (new PleskApiClient(new StubPanelTransport(server), logger), server, logger);
    }

    /// <summary>Builds a valid customer reply of an exact size, by padding it with an XML comment.</summary>
    /// <param name="size">The size in bytes; the reply is plain ASCII, so a character is a byte.</param>
    /// <returns>The reply, which parses as a customer that exists.</returns>
    private static string CustomerReplyOfSize(long size)
    {
        const string closing = "</packet>";
        var reply = PleskReplies.ActiveCustomer;
        var padding = (int)size - reply.Length - "<!---->".Length;
        return reply[..^closing.Length] + "<!--" + new string('a', padding) + "-->" + closing;
    }

    /// <summary>Builds a valid customer reply of an exact size whose length the response does not announce.</summary>
    /// <param name="size">The size in bytes.</param>
    /// <returns>The response content.</returns>
    private static UnknownLengthContent UnannouncedCustomerReply(long size)
    {
        return new UnknownLengthContent(Encoding.ASCII.GetBytes(CustomerReplyOfSize(size)));
    }

    /// <summary>A key that cannot be an HTTP header value is reported as the plugin's own exception, and nothing is
    /// sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenTheKeyCannotBeAHeader()
    {
        var (client, server, _) = Build();

        var act = () => client.FindCustomerAsync(new PleskConnection("https://plesk.example.com:8443", "bad\nkey"),
            "user", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }

    /// <summary>A value that cannot be written into the packet is reported as the plugin's own exception, and nothing
    /// is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenAValueCannotBeWrittenIntoThePacket()
    {
        var (client, server, _) = Build();

        var act = () => client.FindCustomerAsync(Connection, "bad\u0001login", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }

    /// <summary>A valid reply of exactly the cap, with its length announced, is read and parsed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OfExactlyTheCap_IsReadAndParsed()
    {
        var (client, server, logger) = Build();
        server.Enqueue(CustomerReplyOfSize(PleskApiClient.MaxResponseBytes));

        var lookup = await client.FindCustomerAsync(Connection, "testuser", CancellationToken.None);

        lookup.Outcome.Should().Be(PleskLookupOutcome.Found);
        logger.Messages.Should().BeEmpty();
    }

    /// <summary>A valid reply of exactly the cap, with no length announced, is read and parsed: the streaming branch
    /// has the same boundary.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OfExactlyTheCap_IsReadAndParsed_WhenItsLengthIsNotAnnounced()
    {
        var (client, server, logger) = Build();
        server.Enqueue(UnannouncedCustomerReply(PleskApiClient.MaxResponseBytes));

        var lookup = await client.FindCustomerAsync(Connection, "testuser", CancellationToken.None);

        lookup.Outcome.Should().Be(PleskLookupOutcome.Found);
        logger.Messages.Should().BeEmpty();
    }

    /// <summary>
    /// A valid reply one byte over the cap, with its length announced, is refused for its size and for nothing else: it
    /// is well formed, so a failure to parse cannot be what stops it.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OneByteOverTheCap_IsRefusedForItsSize()
    {
        var (client, server, logger) = Build();
        server.Enqueue(CustomerReplyOfSize(PleskApiClient.MaxResponseBytes + 1));

        var act = () => client.FindCustomerAsync(Connection, "testuser", CancellationToken.None);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().Contain("size cap");
        logger.Messages.Should().NotContain(message => message.Contains("not a Plesk reply"));
    }

    /// <summary>A valid reply one byte over the cap, with no length announced, is stopped while it is read.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OneByteOverTheCap_IsRefusedForItsSize_WhenItsLengthIsNotAnnounced()
    {
        var (client, server, logger) = Build();
        server.Enqueue(UnannouncedCustomerReply(PleskApiClient.MaxResponseBytes + 1));

        var act = () => client.FindCustomerAsync(Connection, "testuser", CancellationToken.None);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().Contain("size cap");
        logger.Messages.Should().NotContain(message => message.Contains("not a Plesk reply"));
    }

    /// <summary>A cancellation while the reply is being read is a cancellation, not an unreachable server.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_Cancelled_WhileItIsRead_ThrowsOperationCanceled()
    {
        var (client, server, _) = Build();
        using var cancellation = new CancellationTokenSource();
        server.Enqueue(new UnknownLengthContent(Encoding.ASCII.GetBytes(PleskReplies.ActiveCustomer), cancellation));

        var act = () => client.FindCustomerAsync(Connection, "testuser", cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
