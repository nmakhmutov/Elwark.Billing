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

    public async Task<Offer?> LoadForUpdateAsync(SkuId sku, CancellationToken cancellationToken)
    {
        var locked = await context.Set<Offer>()
            .AsNoTracking()
            .ForUpdate()
            .Where(offer => offer.Sku == sku)
            .Select(offer => offer.Sku)
            .ToListAsync(cancellationToken);
        if (locked.IsEmpty)
            return null;

        var loaded = await context.Set<Offer>()
            .Include(offer => offer.Prices)
            .ThenInclude(price => price.ProviderItems)
            .AsSplitQuery()
            .SingleAsync(offer => offer.Sku == sku, cancellationToken);

        return loaded;
    }

    public async Task<SkuId?> FindSkuAsync(PriceId id, CancellationToken cancellationToken)
    {
        var holders = await context.Set<OfferPrice>()
            .AsNoTracking()
            .Where(price => price.Id == id)
            .Select(price => price.Sku)
            .ToListAsync(cancellationToken);

        return holders.IsEmpty ? null : holders[0];
    }

    public void Add(Offer offer) =>
        context.Add(offer);

    public void Remove(Offer offer) =>
        context.Remove(offer);

    public void Remove(OfferPrice price) =>
        context.Remove(price);
}
