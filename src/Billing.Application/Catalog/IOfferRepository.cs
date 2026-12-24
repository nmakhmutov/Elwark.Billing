using Billing.Domain;
using Billing.Domain.Offers;

namespace Billing.Application.Catalog;

public interface IOfferRepository
{
    Task<Offer?> LoadSharedAsync(SkuId sku, CancellationToken cancellationToken);

    Task<Offer?> LoadForCreationAsync(SkuId sku, CancellationToken cancellationToken);

    void Add(Offer offer);
}
