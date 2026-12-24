using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.PaymentProviders;
using Mediator;

namespace Billing.Application.Checkouts.GetFakeCheckout;

public sealed record GetFakeCheckoutQuery(CheckoutId Id) : IQuery<Result<FakeCheckoutView>>;

internal sealed class GetFakeCheckoutQueryHandler(ICheckoutReader checkouts, TimeProvider clock)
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

        var state = new CheckoutState(stored.Status, stored.Url, stored.ExpiresAt, clock.UtcNow);
        var view = new FakeCheckoutView(stored.Sku, stored.Price, state.Status, state.Url is not null);

        return new Success<FakeCheckoutView>(view);
    }
}
