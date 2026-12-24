using Billing.Application.Catalog;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class OfferRepository(BillingDbContext context) : IOfferRepository
{
    public async Task<Offer?> LoadSharedAsync(SkuId sku, CancellationToken cancellationToken)
    {
        var locked = await context.Set<Offer>()
            .AsNoTracking()
            .ForShare()
            .Where(offer => offer.Sku == sku)
            .Select(offer => offer.Sku)
            .ToListAsync(cancellationToken);
        if (locked.IsEmpty)
            return null;

        var loaded = await context.Set<Offer>()
            .AsNoTracking()
            .Include(offer => offer.Prices)
            .ThenInclude(price => price.ProviderItems)
            .AsSplitQuery()
            .SingleAsync(offer => offer.Sku == sku, cancellationToken);

        return loaded;
    }

    public async Task<Offer?> LoadForCreationAsync(SkuId sku, CancellationToken cancellationToken)
    {
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForOffer(sku), cancellationToken);
        var offer = await LoadSharedAsync(sku, cancellationToken);

        return offer;
    }

    public void Add(Offer offer) =>
        context.Add(offer);
}
