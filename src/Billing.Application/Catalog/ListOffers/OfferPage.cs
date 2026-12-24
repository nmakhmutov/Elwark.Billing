using Billing.Domain;

namespace Billing.Application.Catalog.ListOffers;

public sealed record OfferPage(IReadOnlyList<ListedOffer> Items, bool HasMore);

public sealed record ListedOffer(SkuId Sku, ProductId ProductId, Money Price, SkuAttributes Attributes);
