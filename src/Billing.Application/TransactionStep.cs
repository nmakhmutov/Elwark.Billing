namespace Billing.Application;

public closed record TransactionStep<T>(T Value)
{
    public sealed record CommitStep(T Value) : TransactionStep<T>(Value)
    {
        public static CommitStep Create(T value) =>
            new(value);
    }

    public sealed record RollbackStep(T Value) : TransactionStep<T>(Value)
    {
        public static RollbackStep Create(T value) =>
            new(value);
    }
}
