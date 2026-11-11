using Microsoft.Extensions.Logging;

namespace Innovayse.Hostpanel.Plugins.Plesk.Tests.Fixtures;

/// <summary>
/// A logger that records every formatted message and exception text it receives, without asserting on them itself.
/// Tests use it to prove the panel's text, a domain or a credential never reaches the log, whichever call writes it.
/// </summary>
/// <typeparam name="T">The category the plugin asks the logger for.</typeparam>
public sealed class CapturingLogger<T> : ILogger<T>
{
    /// <summary>Gets every message formatted through <see cref="Log{TState}"/>, in order.</summary>
    public List<string> Messages { get; } = [];

    /// <inheritdoc/>
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull
    {
        return NullScope.Instance;
    }

    /// <inheritdoc/>
    public bool IsEnabled(LogLevel logLevel)
    {
        return true;
    }

    /// <inheritdoc/>
    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter)
    {
        Messages.Add(formatter(state, exception));
        if (exception is not null)
        {
            // The exception text is a channel of its own a credential could leak through.
            Messages.Add(exception.ToString());
        }
    }
}
