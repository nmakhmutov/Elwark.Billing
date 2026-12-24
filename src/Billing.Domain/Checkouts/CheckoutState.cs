namespace Billing.Domain.Checkouts;

public sealed record CheckoutState
{
    public CheckoutState(CheckoutStatus stored, HostedUrl? url, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        Status = stored == CheckoutStatus.Pending && now >= expiresAt ? CheckoutStatus.Expired : stored;
        Url = Status == CheckoutStatus.Pending ? url : null;
        ExpiresAt = expiresAt;
    }

    public CheckoutStatus Status { get; }

    public HostedUrl? Url { get; }

    public DateTimeOffset ExpiresAt { get; }
}
