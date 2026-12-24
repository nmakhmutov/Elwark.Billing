using Billing.Domain.Offers;
using DomainProviderItem = Billing.Domain.ProviderItem;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ProviderBinding
{
    internal ProviderRoute ToDomain() =>
        new(
            V1.ProviderId.ToDomain(ProviderId),
            DomainProviderItem.TryParse(ProviderItem, out var item)
                ? item
                : throw "provider_item".ToInvalidArgument(),
            Active,
            Priority.ToPriority()
        );

    internal static ProviderBinding From(ProviderRoute route) =>
        new()
        {
            ProviderId = V1.ProviderId.From(route.ProviderId),
            ProviderItem = route.Item.Value,
            Active = route.Active,
            Priority = route.Priority
        };
}
