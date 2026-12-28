using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainStatus = Billing.Domain.Checkouts.CheckoutStatus;

namespace Billing.Integration.Tests.Payments;

public sealed class ProviderEventProcessingTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    [Fact]
    public async Task Process_PaidEvent_WritesOrderAndOutboxInOneTransaction()
    {
        var checkout = await OpenAsync();
        await using var broken = await BreakOutboxAsync();

        await DeliverAsync(Paid(checkout));

        Assert.Empty(await OrdersAsync());
        Assert.Equal(DomainStatus.Completed, (await StoredCheckoutAsync(checkout)).Status);
        Assert.Equal(ProviderEventStatus.Pending, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task Process_TransientFailure_WorkerRecoversRecordedEvent()
    {
        var checkout = await OpenAsync();
        await using var broken = await BreakOutboxAsync();
        await DeliverAsync(Paid(checkout));
        await broken.DisposeAsync();
        Clock.Advance(TimeSpan.FromMinutes(1));

        var run = await ProcessAsync();

        Assert.Equal(1, run.ProcessedCount);
        Assert.Equal(0, run.RetryScheduledCount);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(ProviderEventStatus.Processed, Assert.Single(await EventsAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    [InlineData(3, 8)]
    [InlineData(4, 16)]
    [InlineData(5, 30)]
    [InlineData(40, 30)]
    public async Task Process_ConsecutiveFailures_IncreasesBackoffUpToThirtyMinutes(int failures, int minutes)
    {
        var checkout = await OpenAsync();
        await using var broken = await BreakOutboxAsync();
        await DeliverAsync(Paid(checkout));
        await MakeDueAsync(failures);

        var run = await ProcessAsync();

        var recorded = Assert.Single(await EventsAsync());
        Assert.Equal(1, run.RetryScheduledCount);
        Assert.Equal(failures + 1, recorded.Attempts);
        Assert.Equal(Clock.GetUtcNow().AddMinutes(minutes), recorded.NextAttemptAt);
    }

    [Fact]
    public async Task Process_LeasedEvent_IsLeftToItsOwner()
    {
        var checkout = await OpenAsync();
        await SeedPaymentAsync(checkout);
        await ClaimAsync();

        var run = await ProcessAsync();

        Assert.Equal(0, run.ProcessedCount);
        Assert.Empty(await OrdersAsync());
    }

    [Fact]
    public async Task Process_ExpiredLease_ProcessesTheAbandonedEvent()
    {
        var checkout = await OpenAsync();
        await SeedPaymentAsync(checkout);
        await ClaimAsync();
        Clock.Advance(TimeSpan.FromMinutes(2));

        var run = await ProcessAsync();

        Assert.Equal(1, run.ProcessedCount);
        Assert.Single(await OrdersAsync());
    }

    [Fact]
    public async Task Process_ReversalEvent_WritesPurchaseReversedToOutbox()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        await DeliverAsync(Refunded(checkout));

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Reversed, order.Status);
        Assert.Equal(ReversalReason.Refund, order.ReversalReason);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_ReversalWithoutCheckoutLink_StillWritesPurchaseReversed()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        await DeliverAsync(Event("chargeback", null, "chargeback-1"));

        Assert.Equal(ReversalReason.Chargeback, Assert.Single(await OrdersAsync()).ReversalReason);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_ChargebackAfterRefund_ReviewsConflictAndPreservesFirstReversal()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await DeliverAsync(Refunded(checkout));
        var first = Assert.Single(await OrdersAsync());

        await DeliverAsync(Event("chargeback", checkout, "chargeback-1"));

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Reversed, order.Status);
        Assert.Equal(ReversalReason.Refund, order.ReversalReason);
        Assert.Equal(first.ReversedAt, order.ReversedAt);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        var conflict = await EventAsync("chargeback-1");
        Assert.Equal(ProviderEventStatus.Review, conflict.Status);
        Assert.Equal(ReviewReason.ProviderOrderConflict, conflict.ReviewReason);
    }

    [Fact]
    public async Task Process_RepeatedRefund_ProcessesDuplicatesWithoutAnotherReversal()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await DeliverAsync(Refunded(checkout));
        var first = Assert.Single(await OrdersAsync());

        await DeliverAsync(Refunded(checkout));
        await DeliverAsync(Refunded(checkout, "refunded-2"));

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Reversed, order.Status);
        Assert.Equal(ReversalReason.Refund, order.ReversalReason);
        Assert.Equal(first.ReversedAt, order.ReversedAt);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-1")).Status);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-2")).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_PendingReversalMatchingPayment_BlocksCompletion()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Refunded(null));

        await DeliverAsync(Paid(checkout));

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
        Assert.All(await EventsAsync(), row => Assert.Equal(ProviderEventStatus.Processed, row.Status));
    }

    [Fact]
    public async Task Process_ReversalOfAnotherAmount_IsSetAside()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        await DeliverAsync(Event("refunded", checkout, "refunded-1", amount: 1));

        Assert.Equal(ReviewReason.QuoteMismatch, (await EventAsync("refunded-1")).ReviewReason);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task Process_ProviderOrderUniqueViolation_DefersAsMismatch()
    {
        var holder = await OpenAsync("request-holder");
        var checkout = await OpenAsync();
        await HoldProviderOrderAsync(holder);

        await DeliverAsync(Paid(checkout));

        var recorded = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, recorded.Status);
        Assert.Equal(ReviewReason.ProviderOrderConflict, recorded.ReviewReason);
        Assert.Empty(await OrdersAsync());
    }

    [Fact]
    public async Task Process_OtherUniqueViolation_IsNotMaskedAsMismatch()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await SeedReversedFactAsync(Assert.Single(await OrdersAsync()));

        await DeliverAsync(Refunded(checkout));

        var recorded = await EventAsync("refunded-1");
        Assert.Equal(ProviderEventStatus.Pending, recorded.Status);
        Assert.Null(recorded.ReviewReason);
        Assert.Equal(1, recorded.Attempts);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    private async Task SeedPaymentAsync(CheckoutId checkout)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var notification = PaymentNotification.Paid.Create(
            new ProviderEventId("paid-1"),
            new ProviderOrderId(ProviderOrder),
            new Money(CatalogSeeding.BasePrice, new Currency("EUR")),
            checkout,
            new ProviderItem(Item)
        );
        context.Add(ProviderEventRow.From(EventId.New(), PaymentProvider.Fake, notification, Clock.GetUtcNow()));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task ClaimAsync()
    {
        await using var scope = Host.CreateScope();
        var events = scope.ServiceProvider.GetRequiredService<IProviderEventRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<Billing.Application.IUnitOfWork>();
        var now = Clock.GetUtcNow();
        var lease = new EventLease(new LeaseId(Guid.CreateVersion7()), now, now.AddMinutes(2));
        await unitOfWork.ExecuteAsync(
            token => events.ClaimDueAsync(lease, 1, token),
            TestContext.Current.CancellationToken
        );
    }

    private async Task HoldProviderOrderAsync(CheckoutId checkout)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        ProviderOrderId? order = new ProviderOrderId(ProviderOrder);
        await context.Set<DomainCheckout>()
            .Where(x => x.Id == checkout)
            .ExecuteUpdateAsync(
                set => set.SetProperty(x => x.ProviderOrderId, order),
                TestContext.Current.CancellationToken
            );
    }

    private async Task SeedReversedFactAsync(Order order)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var payload = new PurchaseReversedPayload(EventId.New(), order.Id, ReversalReason.Refund, TestTime.Now);
        context.Add(OutboxRow.From(order.ProductId, payload, TestTime.Now));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
