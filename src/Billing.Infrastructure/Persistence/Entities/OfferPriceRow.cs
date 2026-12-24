using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class OfferPriceRow
{
    public PriceId Id { get; private set; }

    public SkuId Sku { get; private set; }

    public long AmountMinor { get; private set; }

    public string Currency { get; private set; } = null!;

    public string? Country { get; private set; }

    public bool Active { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public uint Version { get; private set; }
}
