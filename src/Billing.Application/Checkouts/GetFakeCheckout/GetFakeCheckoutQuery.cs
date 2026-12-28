using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Checkouts.GetFakeCheckout;

public sealed record GetFakeCheckoutQuery(CheckoutId Id) : IQuery<Result<FakeCheckoutView>>;

internal sealed class GetFakeCheckoutQueryHandler(ICheckoutReader checkouts, IOrderReader orders, TimeProvider clock)
    : IQueryHandler<GetFakeCheckoutQuery, Result<FakeCheckoutView>>
{
    public async ValueTask<Result<FakeCheckoutView>> Handle(
        GetFakeCheckoutQuery query,
        CancellationToken cancellationToken
    )
    {
        var stored = await checkouts.FindFakeAsync(query.Id, cancellationToken);
        if (stored is null)
            return new Failure.CheckoutNotFound();

        var reversed = await orders.IsReversedAsync(query.Id, cancellationToken);

        var view = FakeCheckoutView.From(stored, reversed, clock.UtcNow);
        if (view.CanRefund)
            view = view with { RefundPending = await orders.HasOpenRefundAsync(query.Id, cancellationToken) };

        return new Success<FakeCheckoutView>(view);
    }
}
