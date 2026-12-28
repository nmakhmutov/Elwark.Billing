using Billing.Application;
using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Billing.Application.Payments;
using Billing.Application.Payments.ConfirmRefundResult;
using Billing.Application.Payments.RefundChecks;
using Billing.Application.Payments.RefundOrder;
using Billing.Application.Payments.RequestRefundCheck;
using Billing.Application.Payments.RetryReviewEvent;
using Billing.Application.Providers;
using Billing.Application.Receipts;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billing.Integration.Tests.Payments;

public sealed class RefundReconciliationTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private readonly ControlledRefund _provider = new();

    private protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.RemoveAll<IPaymentRefunds>();
        services.RemoveAll<IPaymentRefundStatus>();
        services.AddSingleton<IPaymentRefunds>(_provider);
        services.AddSingleton<IPaymentRefundStatus>(_provider);
    }

    [Fact]
    public async Task Reconcile_PendingAcrossScheduleAndRestart_PreservesAgeAndDoesNotRepeatPayment()
    {
        await StartRefundAsync();
        var started = Clock.UtcNow;
        var minutes = new[] { 1, 5, 15, 60, 420, 780, 1140, 1500 };
        var previous = 0;
        foreach (var minute in minutes)
        {
            Clock.Advance(TimeSpan.FromMinutes(minute - previous));
            await using var restarted = await ApiHost.StartAsync(Settings(), ConfigureServices);
            await restarted.ProcessProviderEventsAsync(TestTokens.Maintenance());
            Assert.Equal(started.AddMinutes(minute), Assert.Single(await OrdersAsync()).LastRefundCheckAt);
            previous = minute;
        }

        Assert.Equal(minutes.Length, _provider.Reads);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(started, Assert.Single(await OrdersAsync()).RefundRequestedAt);
    }

    [Fact]
    public async Task Reconcile_At24Hours_ExposesUnresolvedBeforeNextCheck()
    {
        await StartRefundAsync();
        Clock.Advance(TimeSpan.FromHours(19));
        await ProcessAsync();
        Assert.Equal(Clock.UtcNow.AddHours(6), Assert.Single(await OrdersAsync()).NextRefundCheckAt);
        Clock.Advance(TimeSpan.FromHours(5) - TimeSpan.FromTicks(10));
        await using var scope = Host.CreateScope();
        var reader = scope.ServiceProvider.GetRequiredService<IRefundReviewReader>();
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty(await reader.ListAsync(Clock.UtcNow, 10, ct));

        Clock.Advance(TimeSpan.FromTicks(10));
        var review = await reader.ListAsync(Clock.UtcNow, 10, ct);

        Assert.Single(review);
        Assert.Equal(1, _provider.Reads);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reconcile_ConfirmedOrRejectedDuringDeletion_CompletesWithoutRepeatPayment(bool confirmed)
    {
        await StartRefundAsync();
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await sender.Send(new ReceiveAccountDeletedCommand(EventId.New(), new AccountId(Account), Clock.UtcNow),
                TestContext.Current.CancellationToken);
        }
        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
        Assert.Equal(new AccountId(Account), Assert.Single(await OrdersAsync()).AccountId);
        await using (var scope = Host.CreateScope())
        {
            var receipts = scope.ServiceProvider.GetRequiredService<IReceiptReader>();
            Assert.Empty(await receipts.ListAsync(new AccountId(Account), null, 10, TestContext.Current.CancellationToken));
        }
        _provider.Observe = request => confirmed
            ? new ProviderRefundObservation.Confirmed(PaymentProvider.Fake, request, new ProviderEventId("proof"), ReversalReason.Refund)
            : new ProviderRefundObservation.Rejected(PaymentProvider.Fake, request);
        Clock.Advance(TimeSpan.FromMinutes(2));

        await ProcessAsync();
        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

        var order = Assert.Single(await OrdersAsync());
        Assert.Null(order.AccountId);
        Assert.Equal(confirmed ? OrderStatus.Reversed : OrderStatus.Paid, order.Status);
        Assert.Empty(await OutboxAsync());
        await using var verify = Host.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        Assert.Empty(await db.Set<AccountDeletionJob>().ToListAsync(ct));
        var attempt = await db.Set<ManualRefundAttempt>().SingleAsync(ct);
        Assert.Equal(confirmed ? ManualRefundOutcome.Confirmed : ManualRefundOutcome.Rejected, attempt.Outcome);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(1, _provider.Reads);
    }

    [Fact]
    public async Task Restore_DeletedAccountWithConfirmedRefund_ReappliesDeletionAndReconcilesTwice()
    {
        await StartRefundAsync();
        var orderId = Assert.Single(await OrdersAsync()).Id;
        var payment = Assert.IsType<ProviderRefundRequest>(_provider.LastPayment);
        var observations = new List<ProviderRefundRequest>();
        var other = new AccountId(Account + 1);
        var otherOrder = OrderId.New();
        await Postgres.SeedPurchaseAsync(otherOrder.Value, other.Value, Clock.UtcNow);
        var deletion = new ReceiveAccountDeletedCommand(EventId.New(), new AccountId(Account), Clock.UtcNow);
        var backup = await Postgres.BackupAsync();
        try
        {
            _provider.Observe = request =>
            {
                observations.Add(request);
                Assert.Equal(payment, request);

                return new ProviderRefundObservation.Confirmed(
                    PaymentProvider.Fake,
                    payment,
                    new ProviderEventId("recovery-proof"),
                    ReversalReason.Refund
                );
            };
            await ReplayDeletionAsync(deletion);
            Clock.Advance(TimeSpan.FromMinutes(2));
            await ProcessAsync();
            await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
            Clock.Advance(TimeSpan.FromDays(30));
            await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
            await using (var expired = Host.CreateScope())
            {
                var db = expired.ServiceProvider.GetRequiredService<BillingDbContext>();
                Assert.Empty(await db.Set<AccountDeletionReceipt>().ToListAsync(TestContext.Current.CancellationToken));
            }

            var settled = (await OrdersAsync()).Single(item => item.Id == orderId);
            Assert.Null(settled.AccountId);
            Assert.Equal(OrderStatus.Reversed, settled.Status);
            await RestoreAndVerifyAsync(backup, deletion, orderId, other, otherOrder);
            await RestoreAndVerifyAsync(backup, deletion, orderId, other, otherOrder);

            Assert.Equal(1, _provider.Payments);
            Assert.Equal(3, _provider.Reads);
            Assert.Equal(3, observations.Count);
            Assert.All(observations, request => Assert.Equal(payment, request));
        }
        finally
        {
            await Postgres.RemoveBackupAsync(backup);
        }
    }

    private async Task RestoreAndVerifyAsync(
        string backup,
        ReceiveAccountDeletedCommand deletion,
        OrderId orderId,
        AccountId other,
        OrderId otherOrder
    )
    {
        await Postgres.RestoreAsync(backup);
        var restored = (await OrdersAsync()).Single(item => item.Id == orderId);
        Assert.Equal(new AccountId(Account), restored.AccountId);
        Assert.Equal(OrderStatus.Paid, restored.Status);
        Assert.Equal(RefundCheckStatus.Waiting, restored.RefundCheckStatus);
        await ReplayDeletionAsync(deletion);
        await ProcessAsync();
        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

        await using var verify = Host.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var orders = await db.Set<Order>().AsNoTracking().ToListAsync(ct);
        var deleted = Assert.Single(orders, item => item.Id == orderId);
        Assert.Null(deleted.AccountId);
        Assert.Empty(deleted.Attributes.Items);
        Assert.Equal(OrderStatus.Reversed, deleted.Status);
        Assert.Equal(other, Assert.Single(orders, item => item.Id == otherOrder).AccountId);
        var receipts = verify.ServiceProvider.GetRequiredService<IReceiptReader>();
        Assert.Empty(await receipts.ListAsync(new AccountId(Account), null, 10, ct));
        Assert.Null(await receipts.FindAsync(new AccountId(Account), orderId, ct));
        Assert.NotNull(await receipts.FindAsync(other, otherOrder, ct));
        Assert.Empty(await db.Set<AccountDeletionJob>().ToListAsync(ct));
        Assert.Empty(await OutboxAsync());
        var attempt = await db.Set<ManualRefundAttempt>().SingleAsync(ct);
        Assert.Equal(ManualRefundOutcome.Confirmed, attempt.Outcome);
        await Postgres.AssertRecoveryOwnersAsync(orderId.Value, otherOrder.Value, other.Value);
    }

    private async Task ReplayDeletionAsync(ReceiveAccountDeletedCommand deletion)
    {
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var result = await sender.Send(deletion, TestContext.Current.CancellationToken);
        Assert.True(Assert.IsType<Success<bool>>(result.Value).Value);
    }

    [Fact]
    public async Task Reconcile_MismatchedEvidence_RequiresReviewWithoutReversal()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(PaymentProvider.Fake,
            request with { Sequence = request.Sequence + 1 }, new ProviderEventId("wrong"), ReversalReason.Refund);
        Clock.Advance(TimeSpan.FromMinutes(1));

        await ProcessAsync();

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(RefundCheckStatus.Review, order.RefundCheckStatus);
        Assert.Equal(RefundReviewReason.PaymentMismatch, order.RefundReviewReason);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(1, _provider.Payments);
    }

    [Fact]
    public async Task Reconcile_ConcurrentWorkers_ClaimsOnceAndReversesOnce()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(PaymentProvider.Fake,
            request, new ProviderEventId("concurrent-proof"), ReversalReason.Refund);
        Clock.Advance(TimeSpan.FromMinutes(1));

        await Task.WhenAll(ProcessAsync(), ProcessAsync());

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(1, _provider.Reads);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Reconcile_ProviderCallInProgress_EnforcesIntervalFromCompletion()
    {
        await StartRefundAsync();
        _provider.Block = true;
        Clock.Advance(TimeSpan.FromMinutes(1));
        var first = ProcessAsync();
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);
        Clock.Advance(TimeSpan.FromSeconds(2));
        await using (var activeScope = Host.CreateScope())
        {
            var activeDb = activeScope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var active = await activeDb.Set<RefundCheckLimit>().SingleAsync(TestContext.Current.CancellationToken);
            Assert.NotNull(active.Lease);
            Assert.True(active.LeaseUntil > Clock.UtcNow);
        }

        await ProcessAsync();
        Assert.Equal(1, _provider.Reads);
        _provider.Release.SetResult();
        await first;

        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var limit = await db.Set<RefundCheckLimit>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Clock.UtcNow.AddSeconds(1), limit.AvailableAt);
        Assert.Null(limit.Lease);
    }

    [Fact]
    public async Task Refund_AfterRejection_RequiresNewOperatorConfirmation()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Rejected(PaymentProvider.Fake, request);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await ProcessAsync();
        var order = Assert.Single(await OrdersAsync());
        var rejectedAt = Clock.UtcNow;
        Clock.Advance(TimeSpan.FromSeconds(1));
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), rejectedAt, Clock.UtcNow.AddMinutes(5), true, true, true);

        var stale = await sender.Send(new RefundOrderCommand(order.Id, "Approved", actor), TestContext.Current.CancellationToken);
        var fresh = await sender.Send(new RefundOrderCommand(order.Id, "Approved", actor with { VerifiedAt = Clock.UtcNow }),
            TestContext.Current.CancellationToken);

        Assert.IsType<Failure.RefundOperatorDenied>(stale.Value);
        Assert.IsType<Failure.ProviderUnavailable>(fresh.Value);
        Assert.Equal(2, _provider.Payments);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await ProcessAsync();
        var secondRejection = Clock.UtcNow;
        Clock.Advance(TimeSpan.FromSeconds(1));
        var reused = await sender.Send(new RefundOrderCommand(order.Id, "Approved", actor with { VerifiedAt = secondRejection }),
            TestContext.Current.CancellationToken);
        var renewed = await sender.Send(new RefundOrderCommand(order.Id, "Approved", actor with { VerifiedAt = Clock.UtcNow }),
            TestContext.Current.CancellationToken);
        Assert.IsType<Failure.RefundOperatorDenied>(reused.Value);
        Assert.IsType<Failure.ProviderUnavailable>(renewed.Value);
        Assert.Equal(3, _provider.Payments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconcile_NotFoundOrNetworkFailure_LeavesAttemptOpen(bool networkFailure)
    {
        await StartRefundAsync();
        _provider.Observe = _ => networkFailure
            ? throw new HttpRequestException()
            : new ProviderRefundObservation.NotFound();
        Clock.Advance(TimeSpan.FromMinutes(1));

        await ProcessAsync();

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(RefundCheckStatus.Waiting, order.RefundCheckStatus);
        Assert.Equal(Clock.UtcNow.AddMinutes(4), order.NextRefundCheckAt);
        Assert.Equal(1, _provider.Payments);
    }

    [Fact]
    public async Task Reconcile_Throttle_PersistsProviderRetryAfter()
    {
        await StartRefundAsync();
        _provider.Observe = _ => new ProviderRefundObservation.Throttled(TimeSpan.FromMinutes(10));
        Clock.Advance(TimeSpan.FromMinutes(1));

        await ProcessAsync();

        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var limit = await db.Set<RefundCheckLimit>().SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(Clock.UtcNow.AddMinutes(10), limit.AvailableAt);
        Clock.Advance(TimeSpan.FromMinutes(4));
        await ProcessAsync();
        Assert.Equal(1, _provider.Reads);
    }

    [Fact]
    public async Task Reconcile_ExpiredProviderLease_NewOwnerAloneCanComplete()
    {
        await StartRefundAsync();
        Clock.Advance(TimeSpan.FromMinutes(1));
        await using var firstScope = Host.CreateScope();
        var checks = firstScope.ServiceProvider.GetRequiredService<IRefundCheckRepository>();
        var unit = firstScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var ct = TestContext.Current.CancellationToken;
        var first = new EventLease(LeaseId.New(), Clock.UtcNow, Clock.UtcNow.AddMinutes(1));
        var interval = TimeSpan.FromMinutes(5);
        var claimed = await unit.ExecuteAsync(token => checks.ClaimAsync(PaymentProvider.Fake, interval, first, token), ct);
        Assert.NotNull(Assert.IsType<TransactionOutcome<RefundCheckClaim?>.Committed>(claimed).Value);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await using var secondScope = Host.CreateScope();
        var secondChecks = secondScope.ServiceProvider.GetRequiredService<IRefundCheckRepository>();
        var secondUnit = secondScope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var tooEarly = new EventLease(LeaseId.New(), Clock.UtcNow, Clock.UtcNow.AddMinutes(1));
        var blocked = await secondUnit.ExecuteAsync(token => secondChecks.ClaimAsync(PaymentProvider.Fake, interval, tooEarly, token), ct);
        Assert.Null(Assert.IsType<TransactionOutcome<RefundCheckClaim?>.Committed>(blocked).Value);
        Clock.Advance(interval);
        var second = new EventLease(LeaseId.New(), Clock.UtcNow, Clock.UtcNow.AddMinutes(1));
        var reclaimed = await secondUnit.ExecuteAsync(token => secondChecks.ClaimAsync(PaymentProvider.Fake, interval, second, token), ct);
        Assert.NotNull(Assert.IsType<TransactionOutcome<RefundCheckClaim?>.Committed>(reclaimed).Value);

        var stale = await unit.ExecuteAsync(token => checks.CompleteAsync(PaymentProvider.Fake, first.Id, TimeSpan.FromSeconds(1), token), ct);
        var current = await secondUnit.ExecuteAsync(token => secondChecks.CompleteAsync(PaymentProvider.Fake, second.Id, TimeSpan.FromSeconds(1), token), ct);

        Assert.False(Assert.IsType<TransactionOutcome<bool>.Committed>(stale).Value);
        Assert.True(Assert.IsType<TransactionOutcome<bool>.Committed>(current).Value);
    }

    [Fact]
    public async Task Reconcile_ChargebackDuringProviderRead_KeepsReviewAndDoesNotPayAgain()
    {
        await StartRefundAsync();
        _provider.Block = true;
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(PaymentProvider.Fake,
            request, new ProviderEventId("late-proof"), ReversalReason.Refund);
        Clock.Advance(TimeSpan.FromMinutes(1));
        var running = ProcessAsync();
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await DeliverAsync(Event("chargeback", null, "chargeback"));
        _provider.Release.SetResult();
        await running;

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(RefundCheckStatus.Review, order.RefundCheckStatus);
        Assert.Equal(ReversalReason.Chargeback, order.ReversalReason);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Reconcile_PartialWebhookDuringStatusRead_DoesNotProcessAnotherProof()
    {
        await StartRefundAsync();
        _provider.Block = true;
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(
            PaymentProvider.Fake,
            request,
            new ProviderEventId("full-refund"),
            ReversalReason.Refund
        );
        Clock.Advance(TimeSpan.FromMinutes(1));
        var running = ProcessAsync();
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await DeliverAsync(Event("refunded", null, "partial-refund", amount: CatalogSeeding.BasePrice - 1));
        _provider.Release.SetResult();
        await running;

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(RefundCheckStatus.Review, order.RefundCheckStatus);
        Assert.Equal(RefundReviewReason.AmountMismatch, order.RefundReviewReason);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        Assert.DoesNotContain(await EventsAsync(), row => row.ProviderEventId == new ProviderEventId("full-refund"));
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(1, _provider.Reads);
    }

    [Fact]
    public async Task Reconcile_ProofForProcessedWebhookAfterPreviousRejection_ConfirmsCurrentAttemptOnce()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Rejected(PaymentProvider.Fake, request);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await ProcessAsync();
        var id = Assert.Single(await OrdersAsync()).Id;
        Clock.Advance(TimeSpan.FromSeconds(1));
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var now = Clock.UtcNow;
            var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(1), true, true, true);
            await sender.Send(new RefundOrderCommand(id, "Approved again", actor), TestContext.Current.CancellationToken);
        }
        _provider.Block = true;
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(PaymentProvider.Fake,
            request, new ProviderEventId("same-proof"), ReversalReason.Refund);
        Clock.Advance(TimeSpan.FromMinutes(1));
        var running = ProcessAsync();
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await DeliverAsync(Refunded(null, "same-proof"));
        _provider.Release.SetResult();
        await running;

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Reversed, order.Status);
        Assert.Equal(RefundCheckStatus.None, order.RefundCheckStatus);
        await using var verify = Host.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<BillingDbContext>();
        var attempts = await db.Set<ManualRefundAttempt>().OrderBy(row => row.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal([ManualRefundOutcome.Rejected, ManualRefundOutcome.Confirmed], attempts.Select(row => row.Outcome));
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        Assert.Equal(2, _provider.Payments);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reconcile_OpenReversalsWithRepeatedPayment_DistinguishesRealConflict(bool chargeback)
    {
        await StartRefundAsync();
        var order = Assert.Single(await OrdersAsync());
        await using (var scope = Host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var first = PaymentNotification.Reversed.Create(new ProviderEventId("open-unspecified"),
                order.ProviderOrderId, order.Price, order.CheckoutId, ReversalReason.Refund);
            var second = PaymentNotification.Reversed.Create(new ProviderEventId("open-specific"),
                order.ProviderOrderId, order.Price, order.CheckoutId,
                chargeback ? ReversalReason.Chargeback : ReversalReason.Refund, chargeback ? null : 1);
            db.Add(ProviderEventRow.From(EventId.New(), PaymentProvider.Fake, first, Clock.UtcNow));
            db.Add(ProviderEventRow.From(EventId.New(), PaymentProvider.Fake, second, Clock.UtcNow));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await DeliverAsync(Paid(order.CheckoutId, "paid-again"));

        var updated = Assert.Single(await OrdersAsync());
        Assert.Equal(chargeback ? RefundCheckStatus.Review : RefundCheckStatus.None, updated.RefundCheckStatus);
        Assert.Equal(chargeback ? RefundReviewReason.ConflictingReversal : null, updated.RefundReviewReason);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task Delete_RefundInReview_RemovesBuyerDetailsWhileKeepingFinancialLink()
    {
        await StartRefundAsync("Duplicate charge for account 42, case 142");
        await DeliverAsync(Event("refunded", null, "partial-refund", amount: CatalogSeeding.BasePrice - 1));
        Assert.Equal(RefundCheckStatus.Review, Assert.Single(await OrdersAsync()).RefundCheckStatus);
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await sender.Send(new ReceiveAccountDeletedCommand(EventId.New(), new AccountId(Account), Clock.UtcNow),
                TestContext.Current.CancellationToken);
        }

        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(new AccountId(Account), order.AccountId);
        Assert.Empty(order.Attributes.Items);
        await using var verify = Host.CreateScope();
        var db = verify.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var attempt = await db.Set<ManualRefundAttempt>().SingleAsync(ct);
        Assert.Equal("Duplicate charge for account #, case 142", attempt.Reason.Value);
        Assert.Single(await db.Set<AccountDeletionJob>().ToListAsync(ct));
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task ConfirmRefundResult_WebhookDuringRead_RejectsStaleWriteWithoutSecondReversal()
    {
        await StartRefundAsync();
        _provider.Block = true;
        _provider.Observe = request => new ProviderRefundObservation.Confirmed(
            PaymentProvider.Fake,
            request,
            new ProviderEventId("proof"),
            ReversalReason.Refund
        );
        var running = ConfirmAsync(Clock.UtcNow);
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        await DeliverAsync(Refunded(null, "proof"));
        _provider.Release.SetResult();

        Assert.IsType<Failure.ConcurrentUpdate>((await running).Value);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(1, _provider.Reads);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task ConfirmRefundResult_VerificationExpiredDuringRead_RejectsWithoutResolution()
    {
        await StartRefundAsync();
        _provider.Block = true;
        _provider.Observe = request => new ProviderRefundObservation.Rejected(
            PaymentProvider.Fake,
            request,
            new ProviderEventId("proof")
        );
        var running = ConfirmAsync(Clock.UtcNow.AddSeconds(-119));
        await _provider.Entered.Task.WaitAsync(TestContext.Current.CancellationToken);

        Clock.Advance(TimeSpan.FromSeconds(2));
        _provider.Release.SetResult();

        Assert.IsType<Failure.RefundOperatorDenied>((await running).Value);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(RefundCheckStatus.Waiting, Assert.Single(await OrdersAsync()).RefundCheckStatus);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmRefundResult_Rejected_RequiresMatchingReference(bool matches)
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Rejected(
            PaymentProvider.Fake,
            request,
            new ProviderEventId(matches ? "proof" : "another-event")
        );

        var result = await ConfirmAsync(Clock.UtcNow);

        Assert.Equal(matches, result.Value is Success<Unit>);
        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(matches ? RefundCheckStatus.None : RefundCheckStatus.Waiting, order.RefundCheckStatus);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(1, _provider.Reads);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task ConfirmRefundResult_RefusalForAnotherOrder_PreservesCurrentAttempt()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Rejected(
            PaymentProvider.Fake,
            request with { OrderId = OrderId.New() },
            new ProviderEventId("proof")
        );

        var result = await ConfirmAsync(Clock.UtcNow);

        Assert.IsType<Failure.RefundPending>(result.Value);
        Assert.Equal(RefundReviewReason.PaymentMismatch, Assert.Single(await OrdersAsync()).RefundReviewReason);
        Assert.Equal(1, _provider.Payments);
        Assert.Equal(1, _provider.Reads);
    }

    [Fact]
    public async Task ConfirmRefundResult_RejectedWithProofFromPreviousAttempt_PreservesSecondAttempt()
    {
        await StartRefundAsync();
        _provider.Observe = request => new ProviderRefundObservation.Rejected(
            PaymentProvider.Fake,
            request,
            new ProviderEventId("proof")
        );
        Assert.IsType<Success<Unit>>((await ConfirmAsync(Clock.UtcNow)).Value);

        await AssertReuseBlockedAsync();
    }

    [Fact]
    public async Task ConfirmRefundResult_ProofUsedByRequestedCheck_PreservesSecondAttempt()
    {
        await StartRefundAsync();
        _provider.Observe = RejectedWithProof;
        var order = Assert.Single(await OrdersAsync());
        var now = Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(1), true, true, true);
        var reference = new RefundAttemptReference(order.Id, 1, order.UpdatedAt);
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var command = new RequestRefundCheckCommand(reference, actor);
            var result = await sender.Send(command, TestContext.Current.CancellationToken);
            Assert.IsType<Success<Unit>>(result.Value);
        }

        await AssertReuseBlockedAsync();
        await AssertAutomaticRejectionAsync();
    }

    [Fact]
    public async Task ConfirmRefundResult_ProofUsedByScheduledCheck_PreservesSecondAttempt()
    {
        await StartRefundAsync();
        _provider.Observe = RejectedWithProof;
        Clock.Advance(TimeSpan.FromMinutes(1));
        await ProcessAsync();

        await AssertReuseBlockedAsync();
        await AssertAutomaticRejectionAsync();
    }

    [Fact]
    public async Task Webhook_UsesManuallyRejectedProofId_RequiresReviewWithoutReversal()
    {
        await StartRefundAsync();
        _provider.Observe = RejectedWithProof;
        Assert.IsType<Success<Unit>>((await ConfirmAsync(Clock.UtcNow)).Value);

        await DeliverAsync(Refunded(null, "proof"));

        Assert.Equal(ReviewReason.ProviderOrderConflict, (await EventAsync("proof")).ReviewReason);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Theory]
    [InlineData("refunded")]
    [InlineData("chargeback")]
    public async Task Webhook_UsesRejectedProofId_LeavesConflictInReviewThroughRetryAndRepeatedPayment(string kind)
    {
        await StartRefundAsync();
        _provider.Observe = RejectedWithProof;
        Clock.Advance(TimeSpan.FromMinutes(1));
        await ProcessAsync();
        var order = Assert.Single(await OrdersAsync());
        var webhook = Event(kind, order.CheckoutId, "proof");

        await DeliverAsync(webhook);
        await DeliverAsync(webhook);
        var conflict = await EventAsync("proof");
        Assert.Equal(ProviderEventStatus.Review, conflict.Status);
        Assert.Equal(ReviewReason.ProviderOrderConflict, conflict.ReviewReason);
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var now = Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(1), true, true, true);
        var command = new RetryReviewEventCommand(conflict.Id, conflict.ProcessedAt!.Value, actor);
        var result = await sender.Send(command, TestContext.Current.CancellationToken);
        await DeliverAsync(Paid(order.CheckoutId, "late-payment"));
        await ProcessAsync();

        Assert.IsType<Failure.EventConflictsWithRejection>(result.Value);
        var warning = Assert.Single(
            Host.Log.Events,
            entry => entry.RenderMessage().Contains("requires review", StringComparison.Ordinal)
        );
        Assert.Equal(Serilog.Events.LogEventLevel.Warning, warning.Level);
        Assert.Contains(conflict.Id.ToString(), warning.RenderMessage(), StringComparison.Ordinal);
        Assert.Contains(nameof(ReviewReason.ProviderOrderConflict), warning.RenderMessage(), StringComparison.Ordinal);
        Assert.Equal(ProviderEventStatus.Review, (await EventAsync("proof")).Status);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        Assert.Equal(1, _provider.Payments);
    }

    private static ProviderRefundObservation RejectedWithProof(ProviderRefundRequest request) =>
        new ProviderRefundObservation.Rejected(PaymentProvider.Fake, request, new ProviderEventId("proof"));

    private async Task AssertAutomaticRejectionAsync()
    {
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var attempts = await db.Set<ManualRefundAttempt>()
            .AsNoTracking()
            .OrderBy(item => item.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);

        Assert.Equal(2, attempts.Count);
        Assert.Equal(ManualRefundOutcome.Rejected, attempts[0].Outcome);
        Assert.Equal(new ProviderEventId("proof"), attempts[0].ConfirmationId);
        Assert.NotNull(attempts[0].ResolvedAt);
        Assert.Null(attempts[0].ConfirmedAt);
        Assert.Null(attempts[0].ConfirmedBy);
        Assert.Null(attempts[0].ConfirmationReason);
        Assert.Equal(ManualRefundOutcome.Unknown, attempts[1].Outcome);
        Assert.Null(attempts[1].ConfirmationId);
    }

    private async Task AssertReuseBlockedAsync()
    {
        Clock.Advance(TimeSpan.FromSeconds(2));
        var id = Assert.Single(await OrdersAsync()).Id;
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var now = Clock.UtcNow;
            var actor = new WriteOperator(
                new AccountId(1234),
                Guid.NewGuid(),
                now,
                now.AddMinutes(1),
                true,
                true,
                true
            );
            var command = new RefundOrderCommand(id, "Second attempt", actor);
            await sender.Send(command, TestContext.Current.CancellationToken);
        }

        var result = await ConfirmAsync(Clock.UtcNow, 2);

        Assert.IsType<Failure.RefundPending>(result.Value);
        Assert.Equal(RefundReviewReason.EventConflict, Assert.Single(await OrdersAsync()).RefundReviewReason);
        Assert.Equal(2, _provider.Payments);
        Assert.Equal(2, _provider.Reads);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    private async Task<Result<Unit>> ConfirmAsync(DateTimeOffset verified, int sequence = 1)
    {
        var order = Assert.Single(await OrdersAsync());
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var actor = new WriteOperator(
            new AccountId(1234),
            Guid.NewGuid(),
            verified,
            Clock.UtcNow.AddMinutes(5),
            true,
            true,
            true
        );
        var reference = new RefundAttemptReference(order.Id, sequence, order.UpdatedAt);
        var command = new ConfirmRefundResultCommand(reference, "proof", "Verified", actor);
        var result = await sender.Send(command, TestContext.Current.CancellationToken);

        return result;
    }

    private async Task StartRefundAsync(string reason = "Approved")
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        var order = Assert.Single(await OrdersAsync());
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var now = Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);
        var result = await sender.Send(new RefundOrderCommand(order.Id, reason, actor), TestContext.Current.CancellationToken);
        Assert.IsType<Failure.ProviderUnavailable>(result.Value);
    }

    private sealed class ControlledRefund : IPaymentRefunds, IPaymentRefundStatus
    {
        private int _payments;
        private int _reads;

        public ProviderId Id => PaymentProvider.Fake;
        public TimeSpan MinimumInterval => TimeSpan.FromSeconds(1);
        public int Payments => _payments;
        public int Reads => _reads;
        public ProviderRefundRequest? LastPayment { get; private set; }
        public bool Block { get; set; }
        public TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Func<ProviderRefundRequest, ProviderRefundObservation> Observe { get; set; } =
            _ => new ProviderRefundObservation.Pending();

        public Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _payments);
            LastPayment = request;

            return Task.FromResult<ProviderRefundResult>(new ProviderRefundResult.Uncertain());
        }

        public async Task<ProviderRefundObservation> ReadAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _reads);
            if (Block)
            {
                Entered.TrySetResult();
                await Release.Task.WaitAsync(cancellationToken);
            }

            return Observe(request);
        }
    }
}
