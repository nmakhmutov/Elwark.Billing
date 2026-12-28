using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class FakeRefund
{
    private FakeRefund() { }

    public OrderId OrderId { get; private set; }

    public int Sequence { get; private set; }

    public CheckoutId CheckoutId { get; private set; }

    public ProviderOrderId ProviderOrderId { get; private set; }

    public Money Amount { get; private set; }

    public ProviderEventId EventId { get; private set; }

    public static FakeRefund Record(ProviderRefundRequest request) =>
        new()
        {
            OrderId = request.OrderId,
            Sequence = request.Sequence,
            CheckoutId = request.CheckoutId,
            ProviderOrderId = request.ProviderOrderId,
            Amount = request.Amount,
            EventId = new ProviderEventId($"fake-refund-{request.OrderId}-{request.Sequence}")
        };

    public ProviderRefundObservation.Confirmed Receipt() =>
        new(PaymentProvider.Fake, new ProviderRefundRequest(OrderId, Sequence, CheckoutId, ProviderOrderId, Amount),
            EventId, ReversalReason.Refund);
}
