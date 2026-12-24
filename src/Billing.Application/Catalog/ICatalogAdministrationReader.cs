using Billing.Domain;
using Billing.Domain.Offers;

namespace Billing.Application.Catalog;

public interface ICatalogAdministrationReader
{
    Task<IReadOnlyList<OfferDetails>> ListOffersAsync(int offset, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<PriceDetails>> ListPricesAsync(
        PriceFilter filter,
        int offset,
        int count,
        CancellationToken cancellationToken
    );
}

public sealed record OfferDetails(
    SkuId Sku,
    ProductId ProductId,
    SkuAttributes Attributes,
    bool Active,
    DateTimeOffset UpdatedAt
);

public sealed record PriceDetails(
    PriceId Id,
    SkuId Sku,
    Money Price,
    Country? Country,
    bool Active,
    DateTimeOffset UpdatedAt,
    IReadOnlyList<ProviderRoute> Routes
);

public sealed record PriceFilter(SkuId? Sku, ProviderId? ProviderId, ProviderItem? ProviderItem, bool? Active);
