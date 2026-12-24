using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Billing.Worker.Tests.Support;

internal sealed class CollectingSink : ILogEventSink
{
    private readonly TaskCompletionSource<LogEvent> _failure =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public Task<LogEvent> FirstFailure => _failure.Task;

    public string Text =>
        string.Join(
            Environment.NewLine,
            Events.Select(entry =>
                $"{entry.RenderMessage()} {string.Join(' ', entry.Properties.Values)} {entry.Exception}"
            )
        );

    public void Emit(LogEvent logEvent)
    {
        Events.Enqueue(logEvent);
        if (logEvent.Properties.ContainsKey("ExceptionType"))
            _failure.TrySetResult(logEvent);
    }
}
