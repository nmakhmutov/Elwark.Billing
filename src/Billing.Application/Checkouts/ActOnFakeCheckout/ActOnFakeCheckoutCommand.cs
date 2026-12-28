using Billing.Application.Checkouts.GetFakeCheckout;
using Billing.Application.Orders;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Domain.PaymentProviders;
using Mediator;

namespace Billing.Application.Checkouts.ActOnFakeCheckout;

public sealed record ActOnFakeCheckoutCommand(CheckoutId Id, FakeCheckoutOperation Operation)
    : ICommand<Result<ReturnUrl>>;

internal sealed class ActOnFakeCheckoutCommandHandler(
    ICheckoutReader checkouts,
    IOrderReader orders,
    IEnumerable<IPaymentSimulator> simulators,
    ProviderEventProcessor processor,
    TimeProvider clock
) : ICommandHandler<ActOnFakeCheckoutCommand, Result<ReturnUrl>>
{
    public async ValueTask<Result<ReturnUrl>> Handle(
        ActOnFakeCheckoutCommand command,
        CancellationToken cancellationToken
    )
    {
        var simulator = simulators.SingleOrDefault(candidate => candidate.Id == PaymentProvider.Fake);
        var stored = await checkouts.FindByProviderAsync(PaymentProvider.Fake, command.Id, cancellationToken);
        if (simulator is null || stored is null)
            return new Failure.CheckoutNotFound();

        var reversed = await orders.IsReversedAsync(command.Id, cancellationToken);
        var view = FakeCheckoutView.From(FakeCheckoutDetails.From(stored), reversed, clock.UtcNow);
        var allowed = command.Operation switch
        {
            FakeCheckoutOperation.Pay or FakeCheckoutOperation.Decline => view.CanPay,
            FakeCheckoutOperation.Refund => view.CanRefund && stored.ProviderOrderId is not null,
            _ => false
        };
        if (!allowed)
            return new Failure.CheckoutActionRefused();

        var notification = command.Operation switch
        {
            FakeCheckoutOperation.Pay => simulator.Pay(command.Id, stored.ProviderItem, stored.Price),
            FakeCheckoutOperation.Decline => simulator.Decline(command.Id, stored.ProviderItem, stored.Price),
            _ => simulator.Refund(command.Id, stored.ProviderOrderId!.Value, stored.Price)
        };
        var accepted = await processor.AcceptAsync(
            PaymentProvider.Fake,
            notification,
            cancellationToken,
            requireActiveCheckout: true
        );

        return accepted.Map(_ => stored.ReturnUrl);
    }
}
