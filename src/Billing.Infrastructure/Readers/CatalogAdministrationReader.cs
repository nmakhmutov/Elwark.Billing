using Billing.Application.Catalog;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class CatalogAdministrationReader(BillingDbContext context) : ICatalogAdministrationReader
{
    public async Task<IReadOnlyList<OfferDetails>> ListOffersAsync(
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var offers = await context.Set<Offer>()
            .AsNoTracking()
            .OrderBy(offer => offer.Sku)
            .Skip(offset)
            .Take(count)
            .Select(offer => new OfferDetails(
                offer.Sku,
                offer.ProductId,
                offer.Attributes,
                offer.Active,
                offer.UpdatedAt
            ))
            .ToListAsync(cancellationToken);

        return offers;
    }

    public async Task<IReadOnlyList<PriceDetails>> ListPricesAsync(
        PriceFilter filter,
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var rows = await Filtered(filter)
            .OrderBy(price => price.Sku)
            .ThenBy(price => price.Id)
            .Skip(offset)
            .Take(count)
            .Select(price => new
            {
                price.Id,
                price.Sku,
                price.Price,
                price.Country,
                price.Active,
                price.UpdatedAt,
                Routes = price.ProviderItems
                    .OrderBy(item => item.Priority)
                    .ThenBy(item => item.ProviderId)
                    .Select(item => new { item.ProviderId, item.Item, item.Active, item.Priority })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new PriceDetails(
                row.Id,
                row.Sku,
                row.Price,
                row.Country,
                row.Active,
                row.UpdatedAt,
                [
                    .. row.Routes
                        .Select(item => new ProviderRoute(item.ProviderId, item.Item, item.Active, item.Priority))
                ]
            ))
            .ToArray();
    }

    private IQueryable<OfferPrice> Filtered(PriceFilter filter)
    {
        var prices = context.Set<OfferPrice>().AsNoTracking();
        if (filter.Sku is { } sku)
            prices = prices.Where(price => price.Sku == sku);

        if (filter.Active is { } active)
            prices = prices.Where(price => price.Active == active);

        prices = (filter.ProviderId, filter.ProviderItem) switch
        {
            ({ } provider, { } item) => prices.Where(price =>
                price.ProviderItems.Any(route => route.ProviderId == provider && route.Item == item)),
            ({ } provider, null) => prices.Where(price =>
                price.ProviderItems.Any(route => route.ProviderId == provider)),
            (null, { } item) => prices.Where(price => price.ProviderItems.Any(route => route.Item == item)),
            (null, null) => prices
        };

        return prices;
    }
}
