using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Billing.Integration.Tests.Support;

internal sealed class CollectingSink : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public void Emit(LogEvent logEvent)
    {
        Events.Enqueue(logEvent);
    }
}
