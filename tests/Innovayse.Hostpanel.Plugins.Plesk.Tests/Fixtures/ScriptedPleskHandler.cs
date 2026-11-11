using System.Net;
using System.Text;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// A stand-in for the Plesk server that answers the next queued reply to each request, so a test states exactly which
/// packets Plesk sends back, in order. A queued failure stands for a transport error or a timeout.
/// </summary>
public sealed class ScriptedPleskHandler : RecordingHandler
{
    /// <summary>
    /// The replies still to be sent, oldest first; each builds a fresh response, or throws for a
    /// failure.
    /// </summary>
    private readonly Queue<Func<HttpResponseMessage>> _replies = new();

    /// <summary>Queues a reply with status 200.</summary>
    /// <param name="body">The response body.</param>
    public void Enqueue(string body)
    {
        Enqueue(HttpStatusCode.OK, body);
    }

    /// <summary>Queues a reply with a given status.</summary>
    /// <param name="status">The HTTP status.</param>
    /// <param name="body">The response body.</param>
    public void Enqueue(HttpStatusCode status, string body)
    {
        _replies.Enqueue(() => new HttpResponseMessage(status)
        {
            Content = new StringContent(body, Encoding.UTF8, "text/xml"),
        });
    }

    /// <summary>
    /// Queues a reply with status 200 whose content the test builds, for a body of a particular
    /// shape.
    /// </summary>
    /// <param name="content">The response content.</param>
    public void Enqueue(HttpContent content)
    {
        _replies.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = content });
    }

    /// <summary>Queues a failure raised instead of a reply, as a transport error or a timeout would be.</summary>
    /// <param name="failure">The exception the send raises.</param>
    public void EnqueueFailure(Exception failure)
    {
        _replies.Enqueue(() => throw failure);
    }

    /// <inheritdoc/>
    protected override HttpResponseMessage Reply(string body)
    {
        if (_replies.Count == 0)
        {
            throw new InvalidOperationException("The stand-in Plesk server has no reply queued for this request.");
        }

        return _replies.Dequeue()();
    }
}
