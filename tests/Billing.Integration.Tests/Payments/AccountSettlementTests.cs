using System.Net;
using Billing.Application;
using Billing.Application.AccountEvents;
using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Billing.Application.Checkouts;
using Billing.Application.Delivery;
using Billing.Application.Payments;
using Billing.Application.Receipts;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Api.Operations;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Order = Billing.Domain.Orders.Order;

namespace Billing.Integration.Tests.Payments;

public sealed class AccountSettlementTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private static readonly TimeSpan Retention = TimeSpan.FromDays(30);
    private static readonly TimeSpan Retry = TimeSpan.FromMinutes(2);
    private static readonly AccountId Buyer = new(Account);
    private static readonly AccountId Other = new(Account + 1);

    [Fact]
    public async Task Clear_ReceiptBoundariesAndMultipleBatches_RemovesOnlyExpiredReceipts()
    {
        const int expiredCount = 501;
        var cutoff = Clock.UtcNow - Retention;
        var newer = EventId.New();
        await using (var scope = Host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            for (var index = 0; index < expiredCount; index++)
            {
                var received = index == 0 ? cutoff : cutoff.AddTicks(-10);
                db.Add(AccountDeletionReceipt.Create(EventId.New(), Buyer, received, received));
            }
            db.Add(AccountDeletionReceipt.Create(newer, Other, cutoff.AddTicks(10), cutoff.AddTicks(10)));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ClearAsync();
        await ClearAsync();

        await using var verify = Host.CreateScope();
        var remaining = await verify.ServiceProvider.GetRequiredService<BillingDbContext>()
            .Set<AccountDeletionReceipt>()
            .SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(newer, remaining.EventId);
    }

    [Fact]
    public async Task Clear_LockedAndConcurrentlyInsertedReceipts_RemovesThemOnRetry()
    {
        var ct = TestContext.Current.CancellationToken;
        var received = Clock.UtcNow - Retention;
        var lockedId = EventId.New();
        await using (var seed = Host.CreateScope())
        {
            var db = seed.ServiceProvider.GetRequiredService<BillingDbContext>();
            db.Add(AccountDeletionReceipt.Create(lockedId, Buyer, received, received));
            await db.SaveChangesAsync(ct);
        }
        await using var owner = Host.CreateScope();
        var context = owner.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        await context.Set<AccountDeletionReceipt>()
            .Where(row => row.EventId == lockedId)
            .ForUpdate()
            .SingleAsync(ct);
        context.Add(AccountDeletionReceipt.Create(EventId.New(), Other, received, received));
        await context.SaveChangesAsync(ct);

        await ClearAsync();
        await transaction.CommitAsync(ct);
        Assert.Equal(2, await CountAsync<AccountDeletionReceipt>());
        await ClearAsync();

        Assert.Equal(0, await CountAsync<AccountDeletionReceipt>());
    }

    [Fact]
    public async Task Clear_FakeCheckoutClosedBeforePayment_RemovesCheckoutAndRefusesLatePayment()
    {
        var checkout = await OpenAsync();
        await DeleteAsync(EventId.New());
        using var page = await Host.GetPublicAsync($"/fake-checkout/{checkout}");
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);

        var result = await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
        await DeliverAsync(Paid(checkout));

        Assert.Equal(0, result.ClearedCount);
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
        Assert.Empty(await OrdersAsync());
        Assert.Empty(await OutboxAsync());
        Assert.Equal(ReviewReason.UnknownCheckout, (await EventAsync("paid-1")).ReviewReason);
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
    }

    [Theory]
    [InlineData("refunded", ReversalReason.Refund)]
    [InlineData("chargeback", ReversalReason.Chargeback)]
    public async Task Clear_SettledPurchase_PreservesPaymentAndAcceptsLateReversal(string kind, ReversalReason reason)
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Event("declined", checkout, "declined-other", "other-order"));
        await DeliverAsync(Paid(checkout));
        var order = (await OrdersAsync()).Single(row => row.Status == OrderStatus.Paid);
        await Postgres.SeedPurchaseAsync(OrderId.New().Value, Other.Value, Clock.UtcNow);
        await DeleteAsync(EventId.New());
        Assert.Empty(await OutboxAsync());

        await ClearAsync();
        var wire = await Operations.GetOrderAsync(new GetOrderRequest { OrderId = WireOrder(order.Id) }, Viewer);
        Assert.Null(wire.Order.AccountId);
        Assert.Empty(wire.Order.Attributes);
        var list = await Operations.ListOrdersAsync(new ListOrdersRequest(), Viewer);
        Assert.Null(list.Orders.Single(item => item.OrderId.Equals(wire.Order.OrderId)).AccountId);
        Assert.Equal(ProviderOrder, wire.Order.ProviderOrderId);
        Assert.Equal(CatalogSeeding.BasePrice, wire.Order.AmountMinor);
        Assert.Equal("EUR", wire.Order.Currency);
        await DeliverAsync(Paid(checkout, "late-paid"));
        await DeliverAsync(Event(kind, null, "late-reversal"));
        await DeliverAsync(Event(kind, null, "late-reversal"));

        var financial = (await OrdersAsync()).Single(row => row.Id == order.Id);
        Assert.Null(financial.AccountId);
        Assert.Equal(order.PurchasedAt, financial.PurchasedAt);
        Assert.Equal(OrderStatus.Reversed, financial.Status);
        Assert.Equal(reason, financial.ReversalReason);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("late-paid")).Status);
        Assert.Empty(await OutboxAsync());
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
        await using var scope = Host.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IReceiptReader>();
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty(await reader.ListAsync(Buyer, null, 10, ct));
        Assert.Null(await reader.FindAsync(Buyer, order.Id, ct));
        Assert.Null(await reader.FindAsync(Other, order.Id, ct));
        Assert.Single(await reader.ListAsync(Other, null, 10, ct));
        Assert.Single(await Postgres.ReadCheckoutsAsync());
    }

    [Fact]
    public async Task Clear_ManualRefundAfterUnlink_UsesFinancialOrderAndKeepsStaffReason()
    {
        var order = await PaidOrderAsync();
        await DeleteAsync(EventId.New());
        await ClearAsync();

        await Operations.RefundOrderAsync(new RefundOrderRequest
        {
            OrderId = WireOrder(order),
            Reason = "Duplicate charge"
        }, Admin);

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var attempt = await db.Set<ManualRefundAttempt>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal("Duplicate charge", attempt.Reason.Value);
        Assert.Equal(ManualRefundOutcome.Confirmed, attempt.Outcome);
    }

    [Fact]
    public Task Clear_UnknownRefund_WaitsThroughReceiptExpiryUntilConfirmed() =>
        CheckOutstandingRefundAsync();

    [Fact]
    public Task Clear_AcceptedRefund_WaitsThroughReceiptExpiryUntilConfirmed() =>
        CheckOutstandingRefundAsync((order, sequence) =>
            order.ResolveManualRefund(sequence, ManualRefundOutcome.Accepted, Clock.UtcNow));

    [Fact]
    public async Task Clear_ReceiptReplayAfterRestore_DetachesRestoredPurchaseAndPreservesOriginalExpiry()
    {
        var id = EventId.New();
        await DeleteAsync(id);
        await Postgres.SeedPurchaseAsync(OrderId.New().Value, Account, Clock.UtcNow);
        Clock.Advance(Retention - TimeSpan.FromSeconds(1));
        Assert.False(await DeleteAsync(id));

        await ClearAsync();
        Assert.Equal(1, await CountAsync<AccountDeletionReceipt>());
        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
        Clock.Advance(TimeSpan.FromSeconds(1));
        await ClearAsync();
        Assert.Equal(0, await CountAsync<AccountDeletionReceipt>());
        Assert.True(await DeleteAsync(id));
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Clear_LeaseLostAfterProviderCheck_NewOwnerAloneCanFinish()
    {
        var checkout = await OpenAsync();
        await DeleteAsync(EventId.New());
        await using var scope = Host.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAccountSettlementRepository>();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var ct = TestContext.Current.CancellationToken;
        var lease = new EventLease(LeaseId.New(), Clock.UtcNow, Clock.UtcNow.AddMinutes(1));
        var claim = await unit.ExecuteAsync(token => repository.ClaimAsync(lease, token), ct);
        var settlement = Assert.IsType<TransactionOutcome<AccountSettlement?>.Committed>(claim).Value!;
        Clock.Advance(TimeSpan.FromMinutes(1));

        var stale = await unit.ExecuteAsync(token => repository.FinishAsync(
            settlement, new Dictionary<CheckoutId, ProviderOrderId> { [checkout] = new("closed-order") },
            new HashSet<CheckoutId> { checkout }, token), ct);
        Assert.False(Assert.IsType<TransactionOutcome<bool>.Committed>(stale).Value);
        Assert.Single(await Postgres.ReadCheckoutsAsync());
        await ClearAsync();
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
    }

    [Fact]
    public async Task Clear_PaymentArrivesAfterDeletion_RecordsMoneyWithoutGrant()
    {
        var checkout = await OpenAsync();
        await DeleteAsync(EventId.New());

        await DeliverAsync(Paid(checkout));
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
        await ClearAsync();

        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
    }

    [Fact]
    public async Task Clear_ConcurrentRefundCommitsWhileWaiting_RereadsOrderUnderLock()
    {
        var order = await PaidOrderAsync();
        await DeleteAsync(EventId.New());
        await using var writing = await BlockingTransaction.StartAsync(Postgres, async (db, token) =>
        {
            var paid = await db.Set<Order>().ForUpdate().SingleAsync(row => row.Id == order, token);
            paid.RequestRefund(Clock.UtcNow);
            Assert.True(ManualRefundReason.TryCreate("Approved", out var reason));
            paid.RecordManualRefund(Other, reason!, Clock.UtcNow);
            await db.SaveChangesAsync(token);
        });

        var cleaning = ClearAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        await writing.CommitAsync();
        await cleaning;

        Assert.Equal(Buyer, Assert.Single(await OrdersAsync()).AccountId);
        Assert.Equal(1, await CountAsync<AccountDeletionJob>());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Clear_StoredReversalDuringDeletion_SettlesRepeatedPaymentWithoutProductDelivery()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await DeleteAsync(EventId.New());
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var payment = await db.Set<Order>().AsNoTracking().SingleAsync(ct);
        var notification = PaymentNotification.Reversed.Create(new ProviderEventId("stored-refund"),
            payment.ProviderOrderId, payment.Price, null, ReversalReason.Refund);
        db.Add(ProviderEventRow.From(EventId.New(), PaymentProvider.Fake, notification, Clock.UtcNow));
        await db.SaveChangesAsync(ct);
        await ClearAsync();
        Assert.Equal(1, await CountAsync<AccountDeletionJob>());

        await DeliverAsync(Paid(checkout, "repeated-paid"));
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
        Clock.Advance(Retry);
        await ClearAsync();

        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
    }

    [Fact]
    public async Task Clear_UnknownProviderAtExpiry_RetainsJobWithoutReopeningCheckout()
    {
        var checkout = await OpenAsync();
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        await db.Set<Billing.Domain.Checkouts.Checkout>()
            .Where(item => item.Id == checkout)
            .ExecuteUpdateAsync(set => set.SetProperty(item => item.ProviderId, GatedProvider.Name), ct);
        await DeleteAsync(EventId.New());
        Clock.Advance(Retention);

        await ClearAsync();

        var pending = Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Null(pending.Url);
        Assert.Null(pending.ReturnUrl);
        Assert.Null(pending.IdempotencyKey);
        Assert.Null(pending.Country);
        Assert.Empty(pending.Attributes.Items);
        Assert.Equal(1, await CountAsync<AccountDeletionJob>());
        Assert.Equal(0, await CountAsync<AccountDeletionReceipt>());
    }

    [Fact]
    public async Task Clear_FailureBetweenCheckoutAndOrder_PreservesPaymentUntilWorkerSettlesIt()
    {
        var checkout = await OpenAsync();
        await using (await BreakOutboxAsync())
            await DeliverAsync(Paid(checkout));
        Assert.Empty(await OrdersAsync());
        Assert.Equal(ProviderEventStatus.Pending, (await EventAsync("paid-1")).Status);
        await DeleteAsync(EventId.New());

        await ClearAsync();
        Assert.Equal(1, await CountAsync<AccountDeletionJob>());
        Assert.Single(await Postgres.ReadCheckoutsAsync());
        Clock.Advance(Retry);
        await ProcessAsync();
        await ClearAsync();

        var order = Assert.Single(await OrdersAsync());
        Assert.Null(order.AccountId);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Deliver_DeletionAfterClaim_RevokesLeaseBeforeSending()
    {
        await PaidOrderAsync();
        await using var scope = Host.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var ct = TestContext.Current.CancellationToken;
        var lease = new EventLease(LeaseId.New(), Clock.UtcNow, Clock.UtcNow.AddMinutes(1));
        var claims = await uow.ExecuteAsync(token => outbox.ClaimDueAsync(new ProductId(TestProducts.Folio),
            lease, 1, token), ct);
        var batch = Assert.IsType<TransactionOutcome<ClaimedBillingEvents>.Committed>(claims).Value;
        var claim = Assert.Single(batch.Readable);

        await DeleteAsync(EventId.New());

        Assert.Empty(await outbox.RetainedAsync([claim.Event.Id], lease.Id, Clock.UtcNow, ct));
        Assert.Empty(await OutboxAsync());
    }

    private async Task CheckOutstandingRefundAsync(Action<Order, int>? acknowledge = null)
    {
        var order = await PaidOrderAsync();
        var ct = TestContext.Current.CancellationToken;
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var tracked = await db.Set<Order>().SingleAsync(ct);
        tracked.RequestRefund(Clock.UtcNow);
        Assert.True(ManualRefundReason.TryCreate("Duplicate charge for account 42, case 142", out var reason));
        var sequence = tracked.RecordManualRefund(Other, reason!, Clock.UtcNow);
        acknowledge?.Invoke(tracked, sequence);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        var id = EventId.New();
        await DeleteAsync(id);

        Clock.Advance(Retention);
        await ClearAsync();
        Assert.Equal(0, await CountAsync<AccountDeletionReceipt>());
        Assert.Equal(1, await CountAsync<AccountDeletionJob>());
        Assert.Equal(Buyer, Assert.Single(await OrdersAsync()).AccountId);
        Assert.Empty(await Postgres.ReadCheckoutsAsync());
        await DeliverAsync(Paid(tracked.CheckoutId, "orphan-replay"));
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("orphan-replay")).Status);
        Assert.Empty(await OutboxAsync());
        var checkoutRepo = scope.ServiceProvider.GetRequiredService<ICheckoutRepository>();
        var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var gate = await unit.ExecuteAsync(token => checkoutRepo.LockActiveAccountAsync(Buyer, token), ct);
        Assert.False(Assert.IsType<TransactionOutcome<bool>.Committed>(gate).Value);
        Assert.True(await DeleteAsync(id));
        await DeliverAsync(Refunded(null));
        Clock.Advance(Retry);
        await ClearAsync();

        Assert.Equal(0, await CountAsync<AccountDeletionJob>());
        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
        var attempt = await db.Set<ManualRefundAttempt>().AsNoTracking().SingleAsync(ct);
        Assert.Equal(order, attempt.OrderId);
        Assert.Equal(Other, attempt.ActorId);
        Assert.Equal("Duplicate charge for account #, case 142", attempt.Reason.Value);
        var scrubbed = await db.Database.SqlQuery<bool>($"""
            SELECT o.account_id IS NULL AND o.attributes->'Items' = '[]'::jsonb
                AND o.amount_minor = {CatalogSeeding.BasePrice} AND o.currency = 'EUR'
                AND a.actor_id = {Other.Value} AND a.reason = 'Duplicate charge for account #, case 142'
                AND NOT EXISTS (SELECT FROM checkouts WHERE account_id = {Account})
                AND NOT EXISTS (SELECT FROM account_deletion_jobs WHERE account_id = {Account})
                AND NOT EXISTS (SELECT FROM outbox WHERE order_id = o.id)
                AND NOT EXISTS (SELECT FROM information_schema.columns
                    WHERE table_schema = 'public'
                      AND table_name IN ('account_deletion_receipts', 'provider_events')
                      AND column_name = 'account_id')
                AND EXISTS (SELECT FROM provider_events WHERE provider_order_id = o.provider_order_id
                    AND kind = {(int)ProviderEventKind.Refunded}
                    AND status = {(int)ProviderEventStatus.Processed}) AS "Value"
            FROM orders o JOIN manual_refund_attempts a ON o.id = a.order_id
            WHERE o.id = {order.Value}
            """).SingleAsync(ct);
        Assert.True(scrubbed);
        Assert.Empty(await OutboxAsync());
    }

    private async Task<bool> DeleteAsync(EventId eventId)
    {
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var result = await sender.Send(new ReceiveAccountDeletedCommand(eventId, Buyer, TestTime.Now),
            TestContext.Current.CancellationToken);

        return Assert.IsType<Success<bool>>(result.Value).Value;
    }

    private Task ClearAsync() => Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

    private async Task<int> CountAsync<T>() where T : class
    {
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var count = await db.Set<T>().CountAsync(TestContext.Current.CancellationToken);

        return count;
    }
}
