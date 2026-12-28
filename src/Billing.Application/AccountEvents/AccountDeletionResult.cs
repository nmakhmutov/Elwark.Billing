namespace Billing.Application.AccountEvents;

public closed record AccountDeletionResult
{
    public sealed record Applied : AccountDeletionResult;
    public sealed record AlreadyApplied : AccountDeletionResult;
    public sealed record Conflict : AccountDeletionResult;
}
