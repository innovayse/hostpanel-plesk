namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// The base of the in-process stand-ins for the Plesk server: it records every request, then asks the subclass for the
/// reply. A test needs no network, no web server and no host fixture.
/// </summary>
public abstract class RecordingHandler : HttpMessageHandler
{
    /// <summary>The requests received so far, in order.</summary>
    private readonly List<RecordedRequest> _requests = [];

    /// <summary>Gets the requests received so far, in order.</summary>
    public IReadOnlyList<RecordedRequest> Requests => _requests;

    /// <summary>Answers one recorded request.</summary>
    /// <param name="body">The request body as text.</param>
    /// <returns>The reply to send; a thrown exception stands for a transport failure.</returns>
    protected abstract HttpResponseMessage Reply(string body);

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        request.Headers.TryGetValues("KEY", out var keys);
        _requests.Add(new RecordedRequest(request.Method, request.RequestUri!.PathAndQuery,
            request.RequestUri.Authority, body, keys?.SingleOrDefault()));
        var reply = Reply(body);

        // A real handler names the request in the response, and the plugin checks the answer came from its server.
        reply.RequestMessage ??= request;
        return reply;
    }
}
