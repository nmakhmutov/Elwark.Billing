using Billing.Domain.Extensions;
using DomainSkuId = Billing.Domain.SkuId;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class SkuId
{
    private const int MaximumLength = 128;

    public static SkuId From(DomainSkuId id) =>
        new() { Value = id.Value };

    public static DomainSkuId ToDomain(SkuId? id) =>
        id is { Value: { Length: <= MaximumLength } value } && value.IsNotEmpty && !value.Any(char.IsControl)
            ? new DomainSkuId(value)
            : throw "sku".ToInvalidArgument();
}
