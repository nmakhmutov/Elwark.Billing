using Serilog.Core;
using Serilog.Events;

namespace Billing.Api.Hosting;

internal sealed class SafeLogSink(Logger output) : ILogEventSink, IDisposable
{
    public const string ExceptionTypeProperty = "ExceptionType";

    public void Emit(LogEvent logEvent)
    {
        if (logEvent.Exception is not { } exception)
        {
            output.Write(logEvent);

            return;
        }

        var properties = logEvent.Properties
            .Select(property => new LogEventProperty(property.Key, property.Value))
            .Append(new LogEventProperty(ExceptionTypeProperty, new ScalarValue(exception.GetType().Name)));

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
