using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Serilog.Events;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainCheckoutId = Billing.Domain.CheckoutId;
using DomainStatus = Billing.Domain.Checkouts.CheckoutStatus;

namespace Billing.Integration.Tests.Payments;

public sealed class PaymentReviewTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private const string ReviewMessage = "requires review";
    private const int LastFailures = 99;
    private static readonly TimeSpan HeldLimit = TimeSpan.FromDays(7);

    [Fact]
    public async Task Process_HeldReversalOfAnotherAmount_IsSetAsideWhenPaymentArrives()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Event("refunded", null, "refunded-1", amount: 1));

        await DeliverAsync(Paid(checkout));

        var reversal = await EventAsync("refunded-1");
        Assert.Equal(ProviderEventStatus.Review, reversal.Status);
        Assert.Equal(ReviewReason.QuoteMismatch, reversal.ReviewReason);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_HeldReversalOfAnotherCheckout_IsSetAsideWhenPaymentArrives()
    {
        var other = await OpenAsync("request-other");
        var checkout = await OpenAsync();
        await DeliverAsync(Refunded(other));

        await DeliverAsync(Paid(checkout));

        var reversal = await EventAsync("refunded-1");
        Assert.Equal(ReviewReason.ProviderOrderConflict, reversal.ReviewReason);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task Process_ReversalLinkedToAnotherCheckout_IsSetAside()
    {
        var other = await OpenAsync("request-other");
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        await DeliverAsync(Refunded(other));

        Assert.Equal(ReviewReason.ProviderOrderConflict, (await EventAsync("refunded-1")).ReviewReason);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Process_HeldReversalBeforeDecline_ReversesTheDeclinedOrder()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Refunded(checkout));

        await DeliverAsync(Declined(checkout));

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-1")).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Process_HeldReversalWithinTheAgeLimit_StaysHeld()
    {
        await DeliverAsync(Refunded(null));
        Clock.Advance(HeldLimit - TimeSpan.FromSeconds(1));

        await ProcessAsync();

        Assert.Equal(ProviderEventStatus.Held, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task Process_HeldReversalPastTheAgeLimit_IsMovedToReview()
    {
        await DeliverAsync(Refunded(null));
        Clock.Advance(HeldLimit);

        await ProcessAsync();

        var reversal = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, reversal.Status);
        Assert.Equal(ReviewReason.PaymentNotReceived, reversal.ReviewReason);
        Assert.Contains(
            Host.Log.Events,
            entry => entry.RenderMessage().Contains(ReviewMessage, StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Process_PaymentAfterAReversalAgedToReview_EndsReversed()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Refunded(checkout));
        Clock.Advance(HeldLimit);
        await ProcessAsync();

        await DeliverAsync(Paid(checkout));

        var reversal = await EventAsync("refunded-1");
        Assert.Equal(ProviderEventStatus.Processed, reversal.Status);
        Assert.Null(reversal.ReviewReason);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Process_LeaseLostBeforeCompletion_RollsBackOrderAndOutbox()
    {
        var checkout = await OpenAsync();
        await SeedAsync(Payment(checkout, "paid-1", ProviderOrder));
        await using var blocker = await HoldOrderAsync();
        var running = ProcessAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        await StealLeaseAsync();

        await blocker.CommitAsync();
        var run = await running;

        Assert.Equal(0, run.ProcessedCount);
        Assert.Empty(await OrdersAsync());
        Assert.Empty(await OutboxAsync());
        Assert.Equal(ProviderEventStatus.Pending, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task Process_LastAllowedAttemptFails_IsSetAsideForReview()
    {
        var checkout = await OpenAsync();
        await using var broken = await BreakOutboxAsync();
        await DeliverAsync(Paid(checkout));
        await MakeDueAsync(LastFailures);

        var run = await ProcessAsync();

        var recorded = Assert.Single(await EventsAsync());
        Assert.Equal(0, run.RetryScheduledCount);
        Assert.Equal(ProviderEventStatus.Review, recorded.Status);
        Assert.Equal(ReviewReason.RetriesExhausted, recorded.ReviewReason);
        Assert.Null(recorded.NextAttemptAt);
        Assert.Contains(
            Host.Log.Events,
            entry => entry.Level == LogEventLevel.Error
                && entry.RenderMessage().Contains(ReviewMessage, StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task Process_UnreadableEvent_IsSetAsideWithoutBlockingOthers()
    {
        var broken = await OpenAsync("request-broken");
        var checkout = await OpenAsync();
        await SeedAsync(Payment(broken, "paid-broken", "order-broken"));
        await SeedAsync(Payment(checkout, "paid-1", ProviderOrder));
        await ExecuteAsync("UPDATE provider_events SET currency = 'x' WHERE provider_event_id = 'paid-broken'");

        var run = await ProcessAsync();

        Assert.Equal(1, run.ProcessedCount);
        Assert.Equal(checkout, Assert.Single(await OrdersAsync()).CheckoutId);
        Assert.Equal(
            (ProviderEventStatus.Review, ReviewReason.Unreadable),
            await StateAsync("paid-broken")
        );
        Assert.Contains(
            Host.Log.Events,
            entry => entry.Level == LogEventLevel.Error
                && entry.RenderMessage().Contains(ReviewMessage, StringComparison.Ordinal)
        );
    }

    [Theory]
    [InlineData("checkout_id = NULL", "ck_provider_events_paid_columns")]
    [InlineData("provider_item = NULL", "ck_provider_events_paid_columns")]
    [InlineData("kind = 2, checkout_id = NULL", "ck_provider_events_declined_columns")]
    [InlineData("kind = 9", "ck_provider_events_kind")]
    public async Task Update_EventWithoutTheColumnsOfItsKind_IsRefused(string assignment, string constraint)
    {
        var checkout = await OpenAsync();
        await SeedAsync(Payment(checkout, "paid-1", ProviderOrder));

        var update = () => ExecuteAsync($"UPDATE provider_events SET {assignment}");

        var error = await Assert.ThrowsAsync<PostgresException>(update);
        Assert.Equal(constraint, error.ConstraintName);
    }

    private static PaymentNotification Payment(DomainCheckoutId checkout, string id, string order) =>
        PaymentNotification.Paid.Create(
            new ProviderEventId(id),
            new ProviderOrderId(order),
            new Money(CatalogSeeding.BasePrice, new Currency("EUR")),
            checkout,
            new ProviderItem(Item)
        );

    private async Task SeedAsync(PaymentNotification notification)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.Add(ProviderEventRow.From(EventId.New(), PaymentProvider.Fake, notification, Clock.GetUtcNow()));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task StealLeaseAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        LeaseId? lease = new LeaseId(Guid.CreateVersion7());
        await context.Set<ProviderEventRow>()
            .ExecuteUpdateAsync(
                set => set.SetProperty(row => row.LeaseId, lease),
                TestContext.Current.CancellationToken
            );
    }

    private async Task<(ProviderEventStatus Status, ReviewReason? Reason)> StateAsync(string id)
    {
        var eventId = new ProviderEventId(id);
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var state = await context.Set<ProviderEventRow>()
            .Where(row => row.ProviderEventId == eventId)
            .Select(row => new { row.Status, row.ReviewReason })
            .SingleAsync(TestContext.Current.CancellationToken);

        return (state.Status, state.ReviewReason);
    }
}
