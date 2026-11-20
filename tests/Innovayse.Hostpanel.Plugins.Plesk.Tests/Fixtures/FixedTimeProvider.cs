namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>A clock that always reads the same moment, so a test states which month traffic is counted from.</summary>
public sealed class FixedTimeProvider : TimeProvider
{
    /// <summary>The moment the clock reads.</summary>
    private readonly DateTimeOffset _now;

    /// <summary>Initializes a new instance of the <see cref="FixedTimeProvider"/> class.</summary>
    /// <param name="now">The moment the clock reads.</param>
    public FixedTimeProvider(DateTimeOffset now)
    {
        _now = now;
    }

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow()
    {
        return _now;
    }
}
