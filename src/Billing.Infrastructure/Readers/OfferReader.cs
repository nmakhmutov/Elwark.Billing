using Billing.Application.Catalog;
using Billing.Domain;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class OfferReader(BillingDbContext context) : IOfferReader
{
    public async Task<IReadOnlyList<CatalogEntry>> ListAsync(
        ProductId productId,
        Country? country,
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var rows = await context.Set<Offer>()
            .AsNoTracking()
            .Where(offer => offer.ProductId == productId && offer.Active)
            .Where(offer => offer.Prices.Any(price =>
                price.Active && (price.Country == null || price.Country == country)))
            .OrderBy(offer => offer.Sku)
            .Skip(offset)
            .Take(count)
            .Select(offer => new
            {
                offer.Sku,
                offer.Attributes,
                Prices = offer.Prices
                    .Where(price => price.Active && (price.Country == null || price.Country == country))
                    .Select(price => new { price.Id, price.Price, price.Country })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new CatalogEntry(
                row.Sku,
                row.Attributes,
                [.. row.Prices.Select(price => new ListedPrice(price.Id, price.Price, price.Country))]
            ))
            .ToArray();
    }
}
