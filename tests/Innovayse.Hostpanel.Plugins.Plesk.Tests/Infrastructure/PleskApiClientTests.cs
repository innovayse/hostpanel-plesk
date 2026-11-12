using System.Text;
using Innovayse.Hostpanel.Plugins.Plesk.Domain;
using Innovayse.Hostpanel.Plugins.Plesk.Domain.Enums;
using Innovayse.Hostpanel.Plugins.Plesk.Infrastructure;
using Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Infrastructure;

/// <summary>
/// Tests for <see cref="PleskApiClient"/> on its own: a request that cannot be built never escapes as a format error
/// and never leaves, a reply is read only up to the size cap whether or not its length is announced, and a body that
/// stalls is cut off by its own deadline while the caller's cancellation stays a cancellation.
/// </summary>
public sealed class PleskApiClientTests
{
    /// <summary>The connection every test sends to; its key cannot work anywhere.</summary>
    private static readonly PleskConnection Connection =
        new("https://plesk.example.com:8443", "key", PleskHarness.Server());

    /// <summary>Builds a client over a scripted server that has no reply, so a request that leaves is a test
    /// failure.</summary>
    /// <param name="bodyTimeout">The body deadline, or null for the client's default.</param>
    /// <returns>The client, the server it sends to and the logger it writes to.</returns>
    private static (PleskApiClient Client, ScriptedPleskHandler Server, CapturingLogger<PleskApiClient> Logger) Build(
        TimeSpan? bodyTimeout = null)
    {
        var server = new ScriptedPleskHandler();
        var logger = new CapturingLogger<PleskApiClient>();
        var transport = new StubPanelTransport(server);
        var client = bodyTimeout is { } timeout
            ? new PleskApiClient(transport, logger, timeout)
            : new PleskApiClient(transport, logger);
        return (client, server, logger);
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

    /// <summary>Builds the bytes of a valid customer reply of an exact size.</summary>
    /// <param name="size">The size in bytes.</param>
    /// <returns>The bytes.</returns>
    private static byte[] CustomerReplyBytes(long size)
    {
        return Encoding.ASCII.GetBytes(CustomerReplyOfSize(size));
    }

    /// <summary>Asks the client for a customer, the call every test here makes.</summary>
    /// <param name="client">The client.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>The lookup.</returns>
    private static Task<PleskLookup<PleskCustomer>> FindCustomerAsync(PleskApiClient client,
        CancellationToken ct = default)
    {
        return client.FindCustomerAsync(Connection, "testuser", ct);
    }

    /// <summary>A key that cannot be an HTTP header value is the plugin's own exception, and nothing is sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenTheKeyCannotBeAHeader()
    {
        var (client, server, _) = Build();
        var badKey = new PleskConnection("https://plesk.example.com:8443", "bad\nkey", PleskHarness.Server());

        var act = () => client.FindCustomerAsync(badKey, "user", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }

    /// <summary>A value that cannot be written into the packet is the plugin's own exception, and nothing is
    /// sent.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_Throws_ThePluginsOwnException_WhenAValueCannotBeWrittenIntoThePacket()
    {
        var (client, server, _) = Build();

        var act = () => client.FindCustomerAsync(Connection, "bad\u0001login", CancellationToken.None);

        await act.Should().ThrowAsync<PleskApiException>();
        server.Requests.Should().BeEmpty();
    }

    /// <summary>An HTTP error status is logged with the operation and thrown, and a refused key is marked as
    /// such.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Request_LogsAndThrows_WhenPleskAnswersAnErrorStatus()
    {
        var (client, server, logger) = Build();
        server.Enqueue(System.Net.HttpStatusCode.Forbidden, string.Empty);

        var act = () => FindCustomerAsync(client);

        var thrown = (await act.Should().ThrowAsync<PleskApiException>()).Which;
        thrown.HttpStatus.Should().Be(403);
        thrown.IsAuthenticationRefusal.Should().BeTrue();
        logger.Messages.Should().ContainSingle(message => message.Contains("customer.get") && message.Contains("403"));
    }

    /// <summary>A valid reply of exactly the cap, with its length announced, is read and parsed.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OfExactlyTheCap_IsReadAndParsed()
    {
        var (client, server, logger) = Build();
        server.Enqueue(CustomerReplyOfSize(PleskApiClient.MaxResponseBytes));

        var lookup = await FindCustomerAsync(client);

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
        server.Enqueue(new StreamedContent(new MemoryStream(CustomerReplyBytes(PleskApiClient.MaxResponseBytes))));

        var lookup = await FindCustomerAsync(client);

        lookup.Outcome.Should().Be(PleskLookupOutcome.Found);
        logger.Messages.Should().BeEmpty();
    }

    /// <summary>
    /// A length announced one byte over the cap is refused before a byte of the body is read: the stream is never
    /// touched. The breach is logged with the operation, and the reply that follows is the size cap, not a parse
    /// failure.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_AnnouncedOneByteOverTheCap_IsRefusedWithoutReadingTheBody()
    {
        var (client, server, logger) = Build();
        var body = new ScriptedStream(Encoding.ASCII.GetBytes(PleskReplies.ActiveCustomer));
        server.Enqueue(new StreamedContent(body, PleskApiClient.MaxResponseBytes + 1));

        var act = () => FindCustomerAsync(client);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().Contain("size cap");
        body.ReadCount.Should().Be(0);
        logger.Messages.Should().ContainSingle(message => message.Contains("customer.get")
            && message.Contains("TooLarge"));
    }

    /// <summary>
    /// A valid reply one byte over the cap, with no length announced, is stopped while it is read. It is well formed,
    /// so a parse failure cannot be what stops it, and the breach is logged with the operation.
    /// </summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_OneByteOverTheCap_IsStoppedWhileItIsRead_WhenItsLengthIsNotAnnounced()
    {
        var (client, server, logger) = Build();
        server.Enqueue(new StreamedContent(new MemoryStream(CustomerReplyBytes(PleskApiClient.MaxResponseBytes + 1))));

        var act = () => FindCustomerAsync(client);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().Contain("size cap");
        logger.Messages.Should().ContainSingle(message => message.Contains("customer.get")
            && message.Contains("TooLarge"));
        logger.Messages.Should().NotContain(message => message.Contains("not a Plesk reply"));
    }

    /// <summary>A caller's cancellation while the body is read is a cancellation, not an unreachable server.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_CancelledByTheCaller_WhileTheBodyIsRead_ThrowsOperationCanceled()
    {
        var (client, server, logger) = Build();
        using var cancellation = new CancellationTokenSource();
        var body = new ScriptedStream(
            Encoding.ASCII.GetBytes(PleskReplies.ActiveCustomer),
            ct =>
            {
                cancellation.Cancel();
                ct.ThrowIfCancellationRequested();
                return ValueTask.CompletedTask;
            });
        server.Enqueue(new StreamedContent(body));

        var act = () => FindCustomerAsync(client, cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        body.ReadCount.Should().Be(2, "the cancellation came during the second read, after the bytes were delivered");
        logger.Messages.Should().BeEmpty();
    }

    /// <summary>A body that stalls is cut off by its own deadline and reported as a server that did not
    /// answer.</summary>
    /// <returns>A task that completes when the assertions have run.</returns>
    [Fact]
    public async Task Reply_ThatStalls_IsCutOffByTheBodyDeadline()
    {
        var (client, server, logger) = Build(TimeSpan.FromMilliseconds(200));
        var body = new ScriptedStream(
            Encoding.ASCII.GetBytes(PleskReplies.ActiveCustomer),
            ct => new ValueTask(Task.Delay(Timeout.Infinite, ct)));
        server.Enqueue(new StreamedContent(body));

        var act = () => FindCustomerAsync(client);

        (await act.Should().ThrowAsync<PleskApiException>()).Which.Message.Should().Contain("could not be reached");
        logger.Messages.Should().ContainSingle(message => message.Contains("customer.get")
            && message.Contains("TimedOut"));
    }
}
