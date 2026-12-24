using System.Collections.Concurrent;
using Serilog.Core;
using Serilog.Events;

namespace Billing.Api.Tests.Support;

internal sealed class CollectingSink : ILogEventSink
{
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    public string Text =>
        string.Join(
            Environment.NewLine,
            Events.Select(entry =>
                $"{entry.RenderMessage()} {string.Join(' ', entry.Properties.Values)} {entry.Exception}"
            )
        );

    public void Emit(LogEvent logEvent) =>
        Events.Enqueue(logEvent);
}
