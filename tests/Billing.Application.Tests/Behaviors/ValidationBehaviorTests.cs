using Billing.Application.Behaviors;
using FluentValidation;
using Mediator;

namespace Billing.Application.Tests.Behaviors;

public sealed class ValidationBehaviorTests
{
    private const int Response = 42;
    private const string Content = "ping";

    [Fact]
    public async Task Handle_NoValidator_PassesRequestAndTokenToHandler()
    {
        var behavior = new ValidationBehavior<PingCommand, Result<int>>([]);
        var request = new PingCommand(Content);
        using var cancellation = new CancellationTokenSource();
        PingCommand? handled = null;
        var handledToken = CancellationToken.None;

        var result = await behavior.Handle(request, (command, token) =>
        {
            handled = command;
            handledToken = token;

            return ValueTask.FromResult<Result<int>>(new Success<int>(Response));
        }, cancellation.Token);

        Assert.Equal(new Success<int>(Response), result.Value);
        Assert.Same(request, handled);
        Assert.Equal(cancellation.Token, handledToken);
    }

    [Fact]
    public async Task Handle_ValidRequest_PassesRequestAndTokenToHandler()
    {
        var validator = new InlineValidator<PingCommand>();
        validator.RuleFor(command => command.Content).NotEmpty();
        var behavior = new ValidationBehavior<PingCommand, Result<int>>([validator]);
        var request = new PingCommand(Content);
        using var cancellation = new CancellationTokenSource();
        PingCommand? handled = null;
        var handledToken = CancellationToken.None;

        var result = await behavior.Handle(request, (command, token) =>
        {
            handled = command;
            handledToken = token;

            return ValueTask.FromResult<Result<int>>(new Success<int>(Response));
        }, cancellation.Token);

        Assert.Equal(new Success<int>(Response), result.Value);
        Assert.Same(request, handled);
        Assert.Equal(cancellation.Token, handledToken);
    }

    [Fact]
    public async Task Handle_InvalidCommand_CombinesSafeErrorsAndSkipsHandler()
    {
        var first = new InlineValidator<PingCommand>();
        first.RuleFor(command => command.Content).NotEmpty().WithErrorCode("required");
        var second = new InlineValidator<PingCommand>();
        second.RuleFor(command => command.Content).Length(1, 10).WithErrorCode("length");
        var behavior = new ValidationBehavior<PingCommand, Result<int>>([first, second]);

        var result = await behavior.Handle(
            new PingCommand(),
            (_, _) => throw new InvalidOperationException(),
            TestContext.Current.CancellationToken
        );

        var failure = Assert.IsType<Failure.Validation>(result.Value);
        Assert.Equal(
            [
                new ValidationError(nameof(PingCommand.Content), "required"),
                new ValidationError(nameof(PingCommand.Content), "length")
            ],
            failure.Errors
        );
    }

    [Fact]
    public async Task Handle_InvalidQuery_ReturnsFailureWithoutInvokingHandler()
    {
        var validator = new InlineValidator<PingQuery>();
        validator.RuleFor(query => query.Id).NotEmpty().WithErrorCode("required");
        var behavior = new ValidationBehavior<PingQuery, Result<int>>([validator]);

        var result = await behavior.Handle(
            new PingQuery(0),
            (_, _) => throw new InvalidOperationException(),
            TestContext.Current.CancellationToken
        );

        var failure = Assert.IsType<Failure.Validation>(result.Value);
        Assert.Equal(new ValidationError(nameof(PingQuery.Id), "required"), Assert.Single(failure.Errors));
    }

    [Fact]
    public async Task Handle_CancelledValidation_PropagatesCancellationWithoutInvokingHandler()
    {
        var validator = new InlineValidator<PingCommand>();
        validator.RuleFor(command => command.Content).NotEmpty();
        var behavior = new ValidationBehavior<PingCommand, Result<int>>([validator]);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            behavior.Handle(
                new PingCommand(),
                (_, _) => throw new InvalidOperationException(),
                cancellation.Token
            ).AsTask()
        );

        Assert.Equal(cancellation.Token, exception.CancellationToken);
    }

    private sealed record PingQuery(int Id) : IQuery<Result<int>>;
}
