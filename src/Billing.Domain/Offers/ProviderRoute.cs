namespace Billing.Domain.Offers;

public sealed record ProviderRoute(ProviderId ProviderId, ProviderItem Item, bool Active, int Priority);
