using System.Diagnostics;
using Billing.Domain;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Behaviors;

internal sealed partial class RequestObservation(
    MediatorDiagnostics diagnostics,
    string requestType,
    CancellationToken cancellationToken,
    ILogger logger
) : IDisposable
{
    private readonly Activity? _activity = diagnostics.Source.StartActivity(requestType)
        ?? (Activity.Current is null ? new Activity(requestType).SetIdFormat(ActivityIdFormat.W3C).Start() : null);
    private readonly ActivityTraceId _traceId = Activity.Current!.TraceId;
    private readonly long _started = Stopwatch.GetTimestamp();
    private string _outcome = "Stopped";
    private string? _domainCode;

    public void Complete(bool rejected) =>
        _outcome = rejected ? "Rejected" : "Completed";

    public void Fail(Exception exception)
    {
        _outcome = exception switch
        {
            OperationCanceledException when cancellationToken.IsCancellationRequested => "Canceled",
            _ => "Failed"
        };

        if (_outcome == "Failed")
        {
            _domainCode = (exception as DomainException)?.Code;
            _activity?.SetStatus(ActivityStatusCode.Error);
        }
    }

    public void Dispose()
    {
        using var activity = _activity;
        if (_outcome == "Stopped" && cancellationToken.IsCancellationRequested)
            _outcome = "Canceled";

        try
        {
            RequestHandled(
                logger,
                _outcome == "Failed" ? LogLevel.Error : LogLevel.Information,
                requestType,
                _traceId.ToHexString(),
                _outcome,
                Stopwatch.GetElapsedTime(_started).TotalMilliseconds,
                _domainCode
            );
        }
        catch (Exception)
        {
            _activity?.SetTag("mediator.logging.failed", true);
        }
    }

    [LoggerMessage(
        Message = "Request {RequestType} {Outcome} in {ElapsedMilliseconds} ms "
            + "(correlation {CorrelationId}, domain code {DomainCode})"
    )]
    private static partial void RequestHandled(
        ILogger logger,
        LogLevel level,
        string requestType,
        string correlationId,
        string outcome,
        double elapsedMilliseconds,
        string? domainCode
    );
}
