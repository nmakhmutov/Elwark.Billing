namespace Billing.Domain.Offers;

public sealed record ListedPrice(PriceId Id, Money Price, Country? Country);
