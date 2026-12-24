namespace Billing.Application;

public closed record FailureKind
{
    public sealed record Invalid : FailureKind;

    public sealed record Conflicting : FailureKind;

    public sealed record Precondition : FailureKind;

    public sealed record Duplicate : FailureKind;

    public sealed record Missing : FailureKind;

    public sealed record Forbidden : FailureKind;

    public sealed record Unavailable : FailureKind;
}
