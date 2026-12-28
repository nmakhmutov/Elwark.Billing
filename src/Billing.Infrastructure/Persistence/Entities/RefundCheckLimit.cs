using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class RefundCheckLimit
{
    private RefundCheckLimit() { }

    public ProviderId ProviderId { get; private set; }

    public DateTimeOffset AvailableAt { get; private set; }

    public LeaseId? Lease { get; private set; }

    public DateTimeOffset? LeaseUntil { get; private set; }

    public void Claim(LeaseId lease, DateTimeOffset until, DateTimeOffset availableAt)
    {
        Lease = lease;
        LeaseUntil = until;
        AvailableAt = availableAt;
    }

    public bool Complete(LeaseId lease, DateTimeOffset now, DateTimeOffset availableAt)
    {
        if (Lease != lease || LeaseUntil <= now)
            return false;

        AvailableAt = availableAt;
        Lease = null;
        LeaseUntil = null;

        return true;
    }

    public static RefundCheckLimit Create(ProviderId provider, DateTimeOffset availableAt) =>
        new() { ProviderId = provider, AvailableAt = availableAt };
}
