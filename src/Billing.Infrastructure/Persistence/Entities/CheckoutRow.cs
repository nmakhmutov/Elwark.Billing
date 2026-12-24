using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class CheckoutRow
{
    public CheckoutId Id { get; private set; }

    public AccountId AccountId { get; private set; }

    public ProductId ProductId { get; private set; }

    public string IdempotencyKey { get; private set; } = null!;

    public SkuId Sku { get; private set; }

    public PriceId PriceId { get; private set; }

    public long AmountMinor { get; private set; }

    public string Currency { get; private set; } = null!;

    public BillingAttribute[] Attributes { get; private set; } = [];

    public ProviderId ProviderId { get; private set; }

    public string ProviderItem { get; private set; } = null!;

    public string ReturnUrl { get; private set; } = null!;

    public string? Url { get; private set; }

    public int Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset? SupersededAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public uint Version { get; private set; }
}
