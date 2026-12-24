namespace Billing.Domain.Offers;

public sealed class ActivePrices(IEnumerable<ListedPrice> prices)
{
    private readonly ListedPrice[] _prices = [.. prices];

    public ListedPrice? For(Country? country) =>
        _prices.FirstOrDefault(price => country is not null && price.Country == country)
        ?? _prices.FirstOrDefault(price => price.Country is null);
}
