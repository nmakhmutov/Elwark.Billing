using Billing.Domain;

namespace Billing.Infrastructure.Persistence;

internal sealed class OfferRow
{
    public SkuId Sku { get; private set; }

    public ProductId ProductId { get; private set; }

    public string Attributes { get; private set; } = null!;

    public bool Active { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }
}
