using System.Diagnostics;
using Billing.Application.Behaviors;
using FluentValidation.Results;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Billing.Application.Tests.Behaviors;

public sealed class RequestLoggingBehaviorTests : IDisposable
{
    private const int Response = 7;
    private const string Sensitive = "private-test-marker";
    private readonly CapturingLogger<RequestLoggingBehavior<PingCommand, Result<int>>> _logger = new();
    private readonly MediatorDiagnostics _diagnostics = new();

    public void Dispose() =>
        _diagnostics.Dispose();

    [Fact]
    public async Task Handle_Success_ReturnsValueAndLogsOneSafeOutcome()
    {
        var behavior = new RequestLoggingBehavior<PingCommand, Result<int>>(_diagnostics, _logger);

        var result = await behavior.Handle(
            new PingCommand(Sensitive),
            (_, _) => ValueTask.FromResult<Result<int>>(new Success<int>(Response)),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(Response, Assert.IsType<Success<int>>(result.Value).Value);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("Completed", entry.Message);
        Assert.Matches(@"correlation [a-f0-9]{32}", entry.Message);
        Assert.DoesNotContain(Sensitive, entry.Message);
        Assert.Null(entry.Exception);
    }

    [Fact]
    public async Task Handle_ValidationFailure_RecordsRejection()
    {
        var behavior = new RequestLoggingBehavior<PingCommand, Result<int>>(_diagnostics, _logger);
        var failure = Failure.Validation.Create([new ValidationFailure(nameof(PingCommand.Content), Sensitive)]);

        var result = await behavior.Handle(
            new PingCommand(Sensitive),
            (_, _) => ValueTask.FromResult<Result<int>>(failure),
            TestContext.Current.CancellationToken
        );

        Assert.Same(failure, result.Value);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains("Rejected", entry.Message);
        Assert.DoesNotContain(Sensitive, entry.Message);
        Assert.Null(entry.Exception);
    }

    [Fact]
    public Task Handle_DependencyTimeout_RecordsFailure() =>
        AssertFailureAsync(
            new OperationCanceledException(Sensitive),
            "Failed",
            LogLevel.Error,
            TestContext.Current.CancellationToken
        );

    [Fact]
    public async Task Handle_CallerCancels_RecordsCancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await AssertFailureAsync(
            new OperationCanceledException(Sensitive),
            "Canceled",
            LogLevel.Information,
            source.Token
        );
    }

    [Fact]
    public Task Handle_HandlerThrows_RecordsFailure() =>
        AssertFailureAsync(
            new InvalidOperationException(Sensitive),
            "Failed",
            LogLevel.Error,
            TestContext.Current.CancellationToken
        );

    [Fact]
    public async Task Handle_LoggerThrowsOnSuccess_PreservesResult()
    {
        var logger = new CapturingLogger<RequestLoggingBehavior<PingCommand, Result<int>>>
        {
            Failure = new OperationCanceledException(Sensitive)
        };
        var behavior = new RequestLoggingBehavior<PingCommand, Result<int>>(_diagnostics, logger);

        var result = await behavior.Handle(
            new PingCommand(),
            (_, _) => ValueTask.FromResult<Result<int>>(new Success<int>(Response)),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(Response, Assert.IsType<Success<int>>(result.Value).Value);
    }

    [Fact]
    public async Task Handle_LoggerThrowsOnFailure_PreservesOriginalException()
    {
        var logger = new CapturingLogger<RequestLoggingBehavior<PingCommand, Result<int>>>
        {
            Failure = new OperationCanceledException(Sensitive)
        };
        var behavior = new RequestLoggingBehavior<PingCommand, Result<int>>(_diagnostics, logger);
        var failure = new InvalidOperationException(Sensitive);

        var error = await Record.ExceptionAsync(() =>
            behavior.Handle(new PingCommand(), (_, _) => throw failure, TestContext.Current.CancellationToken).AsTask()
        );

        Assert.Same(failure, error);
    }

    private async Task AssertFailureAsync(Exception failure, string outcome, LogLevel level, CancellationToken token)
    {
        Activity? stopped = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source == _diagnostics.Source,
            Sample = (ref _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity => stopped = activity
        };
        ActivitySource.AddActivityListener(listener);
        var behavior = new RequestLoggingBehavior<PingCommand, Result<int>>(_diagnostics, _logger);

        var thrown = await Record.ExceptionAsync(() =>
            behavior.Handle(new PingCommand(Sensitive), (_, _) => throw failure, token).AsTask()
        );

        Assert.Same(failure, thrown);
        var entry = Assert.Single(_logger.Entries);
        Assert.Equal(level, entry.Level);
        Assert.Contains(outcome, entry.Message);
        Assert.DoesNotContain(Sensitive, entry.Message);
        Assert.Null(entry.Exception);
        Assert.NotNull(stopped);
        Assert.Equal(nameof(PingCommand), stopped.OperationName);
        Assert.Equal(level == LogLevel.Error ? ActivityStatusCode.Error : ActivityStatusCode.Unset, stopped.Status);
        Assert.Null(stopped.StatusDescription);
        Assert.Empty(stopped.Events);
        Assert.Empty(stopped.TagObjects);
    }
}
