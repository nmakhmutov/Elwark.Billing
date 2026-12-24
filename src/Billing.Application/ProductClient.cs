using System.Collections.Immutable;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application;

public sealed record ProductClient(ProductId ProductId, ImmutableArray<WebOrigin> ReturnOrigins)
{
    public bool Allows(ReturnUrl url) =>
        ReturnOrigins.Any(origin => origin.Contains(url));
}
