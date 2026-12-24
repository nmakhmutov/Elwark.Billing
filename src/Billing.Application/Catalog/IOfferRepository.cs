using Billing.Domain;
using Billing.Domain.Offers;

namespace Billing.Application.Catalog;

public interface IOfferRepository
{
    Task<Offer?> LoadSharedAsync(SkuId sku, CancellationToken cancellationToken);

    Task<Offer?> LoadForCreationAsync(SkuId sku, CancellationToken cancellationToken);

    Task<Offer?> LoadForUpdateAsync(SkuId sku, CancellationToken cancellationToken);

    Task<SkuId?> FindSkuAsync(PriceId id, CancellationToken cancellationToken);

    void Add(Offer offer);

    void Remove(Offer offer);

    void Remove(OfferPrice price);
}
