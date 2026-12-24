using Microsoft.Extensions.Logging;

namespace Billing.Application.Tests.Behaviors;

public sealed class CapturingLogger<T> : ILogger<T>
{
    private readonly List<LogEntry> _entries = [];

    public Exception? Failure { get; init; }

    public IReadOnlyList<LogEntry> Entries =>
        _entries;

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
        null;

    public bool IsEnabled(LogLevel logLevel) =>
        true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter
    )
    {
        if (Failure is not null)
            throw Failure;

        _entries.Add(new LogEntry(logLevel, exception, formatter(state, exception)));
    }
}
