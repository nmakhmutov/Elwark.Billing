using Billing.Application.Checkouts;
using Billing.Application.Orders;
using Billing.Application.Payments;
using Billing.Application.Payments.RefundChecks;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using EventId = Billing.Domain.EventId;

namespace Billing.Application.Tests.Support;

internal sealed class PaymentScenario
{
    public const string ProviderOrder = "order-1";
    public const string Item = "item";

    public PaymentScenario()
    {
        Events.ResolveAsync(
                Arg.Any<EventId>(),
                Arg.Any<LeaseId>(),
                Arg.Any<EventResolution>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(true);
        Events.ClaimAsync(
                Arg.Any<ProviderId>(),
                Arg.Any<ProviderEventId>(),
                Arg.Any<EventLease>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(new ClaimedProviderEvents([], []));
        Events.ExpireHeldAsync(
                Arg.Any<DateTimeOffset>(),
                Arg.Any<DateTimeOffset>(),
                Arg.Any<int>(),
                Arg.Any<CancellationToken>()
            )
            .Returns(Array.Empty<EventId>());
        Evidence = new RefundEvidenceRecorder(Orders, Events, UnitOfWork, Clock);
        Processor = new ProviderEventProcessor(
            Events,
            Substitute.For<ICheckoutRepository>(),
            Orders,
            UnitOfWork,
            Clock,
            NullLogger<ProviderEventProcessor>.Instance
        );
    }

    public static Money Price { get; } = new(4900, new Currency("EUR"));

    public FakeTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    public IProviderEventRepository Events { get; } = Substitute.For<IProviderEventRepository>();

    public IOrderRepository Orders { get; } = Substitute.For<IOrderRepository>();

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public IRefundCheckRepository Checks { get; } = Substitute.For<IRefundCheckRepository>();

    public RefundEvidenceRecorder Evidence { get; }

    public ProviderEventProcessor Processor { get; }

    public Checkout Reserve()
    {
        var now = Clock.GetUtcNow();
        var request = new CheckoutRequest(
            new ProductId("folio"),
            new AccountId(42),
            new IdempotencyKey("key"),
            new SkuId("sku"),
            null,
            new ReturnUrl("https://folio.example.test/done")
        );
        var quote = new CheckoutQuote(
            new PriceId(Guid.CreateVersion7()),
            Price,
            SkuAttributes.None,
            PaymentProvider.Fake,
            new ProviderItem(Item)
        );

        return Checkout.Reserve(new CheckoutId(Guid.CreateVersion7()), request, quote, now + Checkout.Window, now);
    }

    public Order PaidOrder()
    {
        var now = Clock.GetUtcNow();
        var order = Order.Open(OrderId.New(), Reserve(), new ProviderOrderId(ProviderOrder), now);
        order.Pay(now);
        Orders.LoadForRefundAsync(order.Id, Arg.Any<CancellationToken>()).Returns(order);
        Orders.LoadAsync(order.Id, Arg.Any<CancellationToken>())
            .Returns(order);

        return order;
    }
}
