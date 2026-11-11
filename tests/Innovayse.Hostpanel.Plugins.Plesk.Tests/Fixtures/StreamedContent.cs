using System.Net;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// Response content that is read as the stream the test gives it, and announces a length only when the test says so: a
/// chunked reply announces none, so the client can stop one that is too long only while it reads.
/// </summary>
public sealed class StreamedContent : HttpContent
{
    /// <summary>The stream the content is read from.</summary>
    private readonly Stream _stream;

    /// <summary>The length the content announces, or null when it announces none.</summary>
    private readonly long? _announcedLength;

    /// <summary>Initializes a new instance of the <see cref="StreamedContent"/> class.</summary>
    /// <param name="stream">The stream the content is read from.</param>
    /// <param name="announcedLength">The length the content announces, or null when it announces none.</param>
    public StreamedContent(Stream stream, long? announcedLength = null)
    {
        _stream = stream;
        _announcedLength = announcedLength;
    }

    /// <inheritdoc/>
    protected override Task<Stream> CreateContentReadStreamAsync()
    {
        return Task.FromResult(_stream);
    }

    /// <inheritdoc/>
    protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(_stream);
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return _stream.CopyToAsync(stream);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = _announcedLength ?? 0;
        return _announcedLength is not null;
    }
}
