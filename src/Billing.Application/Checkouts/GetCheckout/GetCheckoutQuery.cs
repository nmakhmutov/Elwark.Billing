using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Checkouts.GetCheckout;

public sealed record GetCheckoutQuery(ProductClient Caller, AccountId AccountId, CheckoutId Id)
    : IQuery<Result<CheckoutState>>;

internal sealed class GetCheckoutQueryHandler(ICheckoutReader checkouts, TimeProvider clock)
    : IQueryHandler<GetCheckoutQuery, Result<CheckoutState>>
{
    public async ValueTask<Result<CheckoutState>> Handle(
        GetCheckoutQuery query,
        CancellationToken cancellationToken
    )
    {
        var stored = await checkouts.FindAsync(query.Caller.ProductId, query.AccountId, query.Id, cancellationToken);

        return stored is null
            ? new Failure.CheckoutNotFound()
            : new Success<CheckoutState>(new CheckoutState(stored.Status, stored.Url, stored.ExpiresAt, clock.UtcNow));
    }
}
