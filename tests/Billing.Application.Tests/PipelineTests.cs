using FluentValidation;
using Mediator;
using Microsoft.Extensions.Logging;

namespace Billing.Application.Tests;

public sealed class PipelineTests
{
    [Fact]
    public async Task Handle_InvalidMessage_StopsBeforeHandler()
    {
        var behavior = new ValidationBehavior<Message, string>([new Validator()]);

        var error = await Assert.ThrowsAsync<ValidationException>(() =>
            behavior.Handle(new Message(""), Fail, TestContext.Current.CancellationToken).AsTask());

        Assert.Equal(nameof(Message.Value), Assert.Single(error.Errors).PropertyName);
    }

    [Fact]
    public async Task Handle_ValidMessage_ReturnsHandlerResult()
    {
        var behavior = new ValidationBehavior<Message, string>([new Validator()]);
        var request = new Message("valid");

        var result = await behavior.Handle(request, Echo, TestContext.Current.CancellationToken);

        Assert.Equal(request.Value, result);
    }

    [Fact]
    public async Task Handle_Success_DoesNotLogPayload()
    {
        var logger = new RecordingLogger();
        var behavior = new RequestLoggingBehavior<Message, string>(logger);
        var request = new Message("sensitive-input");

        await behavior.Handle(request, Echo, TestContext.Current.CancellationToken);

        var text = Assert.Single(logger.Events);
        Assert.Contains(nameof(Message), text);
        Assert.DoesNotContain(request.Value, text);
    }

    [Fact]
    public async Task Handle_Failure_PropagatesWithoutLoggingExceptionData()
    {
        var logger = new RecordingLogger();
        var behavior = new RequestLoggingBehavior<Message, string>(logger);
        var request = new Message("sensitive-input");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            behavior.Handle(request, Fail, TestContext.Current.CancellationToken).AsTask());

        Assert.Equal(request.Value, error.Message);
        Assert.DoesNotContain(request.Value, Assert.Single(logger.Events));
    }

    private static ValueTask<string> Echo(Message message, CancellationToken ct) => new(message.Value);

    private static ValueTask<string> Fail(Message message, CancellationToken ct) =>
        throw new InvalidOperationException(message.Value);

    private sealed record Message(string Value) : IQuery<string>;

    private sealed class Validator : AbstractValidator<Message>
    {
        public Validator() => RuleFor(x => x.Value).NotEmpty();
    }

    private sealed class RecordingLogger : ILogger<RequestLoggingBehavior<Message, string>>
    {
        public List<string> Events { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) => Events.Add(formatter(state, exception) + exception);
    }
}
