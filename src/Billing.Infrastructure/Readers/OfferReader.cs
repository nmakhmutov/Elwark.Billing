using Billing.Application.Catalog;
using Billing.Application.Catalog.ListOffers;
using Billing.Domain;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class OfferReader(BillingDbContext context) : IOfferReader
{
    public async Task<IReadOnlyList<ListedOffer>> ListAsync(
        ProductId productId,
        Country? country,
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var offers = await context.Set<Offer>()
            .AsNoTracking()
            .Where(offer => offer.ProductId == productId && offer.Active)
            .SelectMany(
                offer => offer.Prices
                    .Where(price => price.Active && (price.Country == null || price.Country == country))
                    .OrderByDescending(price => price.Country != null)
                    .Take(1),
                (offer, price) => new { offer.Sku, price.Price, offer.Attributes }
            )
            .OrderBy(offer => offer.Sku)
            .Skip(offset)
            .Take(count)
            .Select(offer => new ListedOffer(offer.Sku, productId, offer.Price, offer.Attributes))
            .ToListAsync(cancellationToken);

        return offers;
    }
}
