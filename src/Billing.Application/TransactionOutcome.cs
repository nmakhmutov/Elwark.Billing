namespace Billing.Application;

public closed record TransactionOutcome<T>
{
    public closed record CommitOutcome : TransactionOutcome<T>;

    public sealed record Committed(T Value) : CommitOutcome
    {
        public static Committed Create(T value) =>
            new(value);
    }

    public sealed record Refused(T Value) : TransactionOutcome<T>
    {
        public static Refused Create(T value) =>
            new(value);
    }

    public sealed record Conflicted : CommitOutcome;

    public sealed record Duplicated : CommitOutcome;
}
