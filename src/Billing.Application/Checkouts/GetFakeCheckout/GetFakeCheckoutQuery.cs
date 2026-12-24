using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.PaymentProviders;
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
        var stored = await checkouts.FindByProviderAsync(PaymentProvider.Fake, query.Id, cancellationToken);
        if (stored is null)
            return new Failure.CheckoutNotFound();

        var reversed = await orders.IsReversedAsync(query.Id, cancellationToken);

        return new Success<FakeCheckoutView>(FakeCheckoutView.From(stored, reversed, clock.UtcNow));
    }
}
