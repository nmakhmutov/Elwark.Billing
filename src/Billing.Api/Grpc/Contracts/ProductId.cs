using Billing.Domain.Extensions;
using DomainProductId = Billing.Domain.ProductId;

namespace Elwark.Contracts.Common.V1;

public sealed partial class ProductId
{
    public static ProductId From(DomainProductId id) =>
        new() { Value = id.Value };

    public static DomainProductId ToDomain(ProductId? id) =>
        id is { Value: { } value } && value.IsNotEmpty && !value.Any(char.IsControl)
            ? new DomainProductId(value)
            : throw "product_id".ToInvalidArgument();
}
