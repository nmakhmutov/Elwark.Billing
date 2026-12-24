using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class OfferRow
{
    public SkuId Sku { get; private set; }

    public ProductId ProductId { get; private set; }

    public BillingAttribute[] Attributes { get; private set; } = [];

    public bool Active { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public uint Version { get; private set; }
}
