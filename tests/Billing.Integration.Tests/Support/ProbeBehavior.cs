using Grpc.Core;

namespace Billing.Integration.Tests.Support;

internal sealed class ProbeBehavior
{
    public Func<ServerCallContext, Task> Invoke { get; set; } = _ => Task.CompletedTask;
}
