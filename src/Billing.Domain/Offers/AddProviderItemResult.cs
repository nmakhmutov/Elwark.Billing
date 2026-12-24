namespace Billing.Domain.Offers;

public closed record AddProviderItemResult
{
    public sealed record Added : AddProviderItemResult;

    public sealed record ProviderAlreadyMapped : AddProviderItemResult;

    public sealed record PriceInactive : AddProviderItemResult;
}
