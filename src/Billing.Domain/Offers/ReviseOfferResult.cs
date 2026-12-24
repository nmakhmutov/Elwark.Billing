namespace Billing.Domain.Offers;

public closed record ReviseOfferResult
{
    public sealed record Revised : ReviseOfferResult;

    public sealed record Unchanged : ReviseOfferResult;

    public sealed record ProductImmutable : ReviseOfferResult;
}
