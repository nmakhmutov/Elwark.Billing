using Billing.Domain;
using Billing.Domain.Offers;

namespace Billing.Application.Catalog;

public interface IOfferReader
{
    Task<IReadOnlyList<CatalogEntry>> ListAsync(
        ProductId productId,
        Country? country,
        int offset,
        int count,
        CancellationToken cancellationToken
    );
}

public sealed record CatalogEntry(SkuId Sku, SkuAttributes Attributes, IReadOnlyList<ListedPrice> Prices);
