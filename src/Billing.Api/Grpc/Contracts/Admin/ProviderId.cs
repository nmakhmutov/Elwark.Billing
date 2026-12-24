using Billing.Domain.Extensions;
using DomainProviderId = Billing.Domain.ProviderId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ProviderId
{
    private const int MaximumLength = 64;

    public static ProviderId From(DomainProviderId id) =>
        new() { Value = id.Value };

    public static DomainProviderId ToDomain(ProviderId? id) =>
        id is { Value: { Length: <= MaximumLength } value } && value.IsNotEmpty && !value.Any(char.IsControl)
            ? new DomainProviderId(value)
            : throw "provider_id".ToInvalidArgument();
}
