using Mediator;

namespace Billing.Application.Tests.Behaviors;

public sealed record PingCommand(string Content = "") : ICommand<Result<int>>;
