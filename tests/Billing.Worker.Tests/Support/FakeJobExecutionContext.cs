using System.Reflection;
using Quartz;

namespace Billing.Worker.Tests.Support;

public class FakeJobExecutionContext : DispatchProxy
{
    public static IJobExecutionContext Create() =>
        Create<IJobExecutionContext, FakeJobExecutionContext>();

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        null;
}
