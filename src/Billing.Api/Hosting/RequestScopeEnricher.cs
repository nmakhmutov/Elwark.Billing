using Serilog.Core;
using Serilog.Events;

namespace Billing.Api.Hosting;

internal sealed class RequestScopeEnricher : ILogEventEnricher
{
    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        logEvent.RemovePropertyIfPresent("RequestPath");
        logEvent.RemovePropertyIfPresent("RequestQueryString");
        logEvent.RemovePropertyIfPresent("QueryString");
        logEvent.RemovePropertyIfPresent("ConnectionId");
    }
}
