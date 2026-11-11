using System.Net;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// Response content that does not know its own length, as a chunked reply does: no <c>Content-Length</c> is reported,
/// so the client can only stop a reply that is too long while it reads. It can also cancel a token half way through the
/// read.
/// </summary>
public sealed class UnknownLengthContent : HttpContent
{
    /// <summary>The bytes to write.</summary>
    private readonly byte[] _bytes;

    /// <summary>The source to cancel after the first half has been written, or null to write everything.</summary>
    private readonly CancellationTokenSource? _cancelHalfWay;

    /// <summary>Initializes a new instance of the <see cref="UnknownLengthContent"/> class.</summary>
    /// <param name="bytes">The bytes to write.</param>
    /// <param name="cancelHalfWay">The source to cancel after the first half has been written, or null to write
    /// everything.</param>
    public UnknownLengthContent(byte[] bytes, CancellationTokenSource? cancelHalfWay = null)
    {
        _bytes = bytes;
        _cancelHalfWay = cancelHalfWay;
    }

    /// <inheritdoc/>
    protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context)
    {
        return SerializeToStreamAsync(stream, context, CancellationToken.None);
    }

    /// <inheritdoc/>
    protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context,
        CancellationToken cancellationToken)
    {
        var half = _bytes.Length / 2;
        await stream.WriteAsync(_bytes.AsMemory(0, half), cancellationToken);
        if (_cancelHalfWay is not null)
        {
            await _cancelHalfWay.CancelAsync();
            cancellationToken.ThrowIfCancellationRequested();
        }

        await stream.WriteAsync(_bytes.AsMemory(half), cancellationToken);
    }

    /// <inheritdoc/>
    protected override bool TryComputeLength(out long length)
    {
        length = 0;
        return false;
    }
}
