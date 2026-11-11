namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>No-op <see cref="IDisposable"/> returned by the capturing logger's <c>BeginScope</c>.</summary>
internal sealed class NullScope : IDisposable
{
    /// <summary>Gets the shared instance.</summary>
    public static readonly NullScope Instance = new();

    /// <inheritdoc/>
    public void Dispose()
    {
    }
}
