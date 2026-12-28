using Billing.Domain.Checkouts;

namespace Billing.Application.Payments;

internal closed record SettlementStep
{
    public sealed record Confirmed(Checkout Checkout) : SettlementStep
    {
        public static Confirmed Create(Checkout checkout) =>
            new(checkout);
    }

    public sealed record Resolved : SettlementStep;

    public sealed record OrderAppeared : SettlementStep;

    public sealed record LeaseLost : SettlementStep;
}
