using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Billing.Integration.Tests.Support;

internal sealed class CollectingSink : ILogEventSink
{
    private readonly TaskCompletionSource<LogEvent> _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public Task<LogEvent> Completion => _completion.Task;

    public void Emit(LogEvent logEvent)
    {
        Events.Enqueue(logEvent);
        if (logEvent.Properties.ContainsKey("StatusCode"))
            _completion.TrySetResult(logEvent);
    }
}
