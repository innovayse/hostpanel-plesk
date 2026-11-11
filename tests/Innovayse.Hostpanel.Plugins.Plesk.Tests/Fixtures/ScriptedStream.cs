namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// A reply body read as a stream: it delivers its bytes, then runs a step the test chose (cancel, stall, or nothing)
/// before it reports the end. It counts its reads, so a test can prove a body was never read.
/// </summary>
public sealed class ScriptedStream : Stream
{
    /// <summary>The bytes to deliver.</summary>
    private readonly byte[] _bytes;

    /// <summary>The step to run once every byte has been delivered, or null to end the stream at once.</summary>
    private readonly Func<CancellationToken, ValueTask>? _whenDrained;

    /// <summary>How many bytes have been delivered.</summary>
    private int _position;

    /// <summary>Initializes a new instance of the <see cref="ScriptedStream"/> class.</summary>
    /// <param name="bytes">The bytes to deliver.</param>
    /// <param name="whenDrained">The step to run once every byte has been delivered, or null to end the stream at
    /// once.</param>
    public ScriptedStream(byte[] bytes, Func<CancellationToken, ValueTask>? whenDrained = null)
    {
        _bytes = bytes;
        _whenDrained = whenDrained;
    }

    /// <summary>Gets how many times the stream was read.</summary>
    public int ReadCount { get; private set; }

    /// <inheritdoc/>
    public override bool CanRead => true;

    /// <inheritdoc/>
    public override bool CanSeek => false;

    /// <inheritdoc/>
    public override bool CanWrite => false;

    /// <inheritdoc/>
    public override long Length => throw new NotSupportedException();

    /// <inheritdoc/>
    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        ReadCount++;
        if (_position >= _bytes.Length)
        {
            if (_whenDrained is not null)
            {
                await _whenDrained(cancellationToken);
            }

            return 0;
        }

        var count = Math.Min(buffer.Length, _bytes.Length - _position);
        _bytes.AsMemory(_position, count).CopyTo(buffer);
        _position += count;
        return count;
    }

    /// <inheritdoc/>
    public override int Read(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException("The client reads asynchronously.");
    }

    /// <inheritdoc/>
    public override void Flush()
    {
    }

    /// <inheritdoc/>
    public override long Seek(long offset, SeekOrigin origin)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void SetLength(long value)
    {
        throw new NotSupportedException();
    }

    /// <inheritdoc/>
    public override void Write(byte[] buffer, int offset, int count)
    {
        throw new NotSupportedException();
    }
}
