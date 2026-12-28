using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeProvider(IOptions<FakeProviderOptions> options)
    : IPaymentProvider, IPaymentSimulator
{
    private const string Paid = "paid";
    private const string Declined = "declined";
    private const string Refunded = "refunded";

    public ProviderId Id => PaymentProvider.Fake;

    public bool IsCheckoutIdempotent => true;

    public Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    )
    {
        var url = new Uri(new Uri(options.Value.PublicOrigin), $"fake-checkout/{request.CheckoutId}");

        return Task.FromResult<ProviderCheckoutResult>(ProviderCheckoutResult.Created.Create(url));
    }

    public PaymentNotification Pay(CheckoutId checkout, ProviderItem item, Money amount)
    {
        var order = OrderOf(checkout);

        return PaymentNotification.Paid.Create(EventOf(order, Paid), order, amount, checkout, item);
    }

    public PaymentNotification Decline(CheckoutId checkout, ProviderItem item, Money amount)
    {
        var order = OrderOf(checkout);

        return PaymentNotification.Declined.Create(EventOf(order, Declined), order, amount, checkout, item);
    }

    public PaymentNotification Refund(CheckoutId checkout, ProviderOrderId payment, Money amount) =>
        Refunding(checkout, payment, amount);

    private static PaymentNotification Refunding(CheckoutId checkout, ProviderOrderId order, Money amount) =>
        PaymentNotification.Reversed.Create(EventOf(order, Refunded), order, amount, checkout, ReversalReason.Refund);

    internal static ProviderOrderId OrderOf(CheckoutId checkout) =>
        new($"fake-{checkout}");

    private static ProviderEventId EventOf(ProviderOrderId order, string kind) =>
        new($"{order}-{kind}");
}
