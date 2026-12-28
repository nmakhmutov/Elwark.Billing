using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class AccountDeletionJob
{
    private AccountDeletionJob() { }

    public AccountId AccountId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset NextAttemptAt { get; private set; }

    public LeaseId? LeaseId { get; private set; }

    public void Claim(LeaseId leaseId, DateTimeOffset until)
    {
        LeaseId = leaseId;
        NextAttemptAt = until;
    }

    public static AccountDeletionJob Create(AccountId accountId, DateTimeOffset createdAt) =>
        new() { AccountId = accountId, CreatedAt = createdAt, NextAttemptAt = createdAt };
}
