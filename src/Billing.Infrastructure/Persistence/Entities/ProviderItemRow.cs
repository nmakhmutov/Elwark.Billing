using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class ProviderItemRow
{
    public PriceId PriceId { get; private set; }

    public ProviderId ProviderId { get; private set; }

    public string ProviderItem { get; private set; } = null!;

    public bool Active { get; private set; }

    public int Priority { get; private set; }
}
