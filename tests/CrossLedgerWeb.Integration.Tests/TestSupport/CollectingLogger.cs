using Microsoft.Extensions.Logging;

namespace CrossLedgerWeb.Integration.Tests.TestSupport;

/// <summary>Captures every formatted log message instead of writing it anywhere -
/// lets a test assert on what a log call actually renders (e.g. that a sensitive value
/// never appears in it) without needing a real logging provider.</summary>
public sealed class CollectingLogger<T> : ILogger<T>
{
    public List<string> Messages { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Messages.Add(formatter(state, exception));
}
