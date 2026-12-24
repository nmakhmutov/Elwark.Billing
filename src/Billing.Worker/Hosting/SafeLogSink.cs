using Serilog.Core;
using Serilog.Events;
using Serilog.Filters;

namespace Billing.Worker.Hosting;

internal sealed class SafeLogSink(Logger output) : ILogEventSink, IDisposable
{
    public const string ExceptionTypeProperty = "ExceptionType";
    public const string Redacted = "redacted";

    private const string QuartzSource = "Quartz";

    private static readonly HashSet<string> ExceptionTextProperties = new(StringComparer.Ordinal)
    {
        "Detail",
        "ExceptionMessage",
        "Message",
        "Reason",
        "ValidationMessage"
    };

    public void Emit(LogEvent logEvent)
    {
        var fromQuartz = Matching.FromSource(QuartzSource)(logEvent);
        if (logEvent.Exception is null && !fromQuartz)
        {
            output.Write(logEvent);

            return;
        }

        var properties = logEvent.Properties
            .Select(property => new LogEventProperty(
                property.Key,
                fromQuartz && ExceptionTextProperties.Contains(property.Key)
                    ? new ScalarValue(Redacted)
                    : property.Value
            ))
            .ToList();
        if (logEvent.Exception is { } exception)
            properties.Add(new LogEventProperty(ExceptionTypeProperty, new ScalarValue(exception.GetType().Name)));

        output.Write(
            new LogEvent(
                logEvent.Timestamp,
                logEvent.Level,
                null,
                logEvent.MessageTemplate,
                properties,
                logEvent.TraceId ?? default,
                logEvent.SpanId ?? default
            )
        );
    }

    public void Dispose() =>
        output.Dispose();
}
