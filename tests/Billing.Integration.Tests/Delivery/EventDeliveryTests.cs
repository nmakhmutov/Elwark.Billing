using System.Globalization;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Serilog.Events;
using DomainReason = Billing.Domain.Orders.ReversalReason;
using WireEventId = Elwark.Contracts.Common.V1.EventId;
using WireReason = Elwark.Contracts.Billing.Events.V1.ReversalReason;

namespace Billing.Integration.Tests.Delivery;

public sealed class EventDeliveryTests(PostgresFixture postgres) : DeliveryTest(postgres)
{
    private const int Batch = 10;
    private const int MoreThanABatch = 11;
    private const string UnconfiguredProduct = "unconfigured";
    private const string SeededSku = "sku";
    private const string SeededCurrency = "EUR";
    private const long SeededAmount = 100;
    private const string ReversedType = "purchase_reversed";
    private const string StuckMessage = "Delivery to product";
    private const string AgeProperty = "AgeSeconds";
    private const string NotAcknowledged = "did not acknowledge";
    private const string TokenPrefix = "header.payload";
    private const string ProductDetail = "private-product-detail";

    private static readonly string[] SeededAttributes = ["seats=3", "tier=pro"];

    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LeaseLength = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan PastTheLease = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan PastTheStuckThreshold = TimeSpan.FromMinutes(16);

    [Fact]
    public async Task Deliver_FolioEndpointConfigured_UsesConfiguredAddress()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);

        var run = await RunAsync();

        Assert.Equal((1, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Equal(ids, Folio.Received.Select(received => received.EventId));
        Assert.Empty(Fit.Received);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_CompletedPurchase_SendsTheStoredPayloadUnchanged()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        var row = Assert.Single(await RowsAsync());

        await RunAsync();

        var completed = Assert.Single(Folio.Received).Request.Completed;
        Assert.Equal(WireEventId.From(row.Id), completed.EventId);
        Assert.Equal(row.OrderId.Value.ToByteArray(true), completed.OrderId.Value.ToByteArray());
        Assert.Equal(Buyer, completed.AccountId.Value);
        Assert.Equal(SeededSku, completed.Sku.Value);
        Assert.Equal(SeededAttributes, completed.Attributes.Select(item => $"{item.Key}={item.Value}"));
        Assert.Equal((SeededAmount, SeededCurrency), (completed.AmountMinor, completed.Currency));
        Assert.Equal(row.OccurredAt, completed.OccurredAt.ToDateTimeOffset());
    }

    [Theory]
    [InlineData(DomainReason.Refund, WireReason.Refund)]
    [InlineData(DomainReason.Chargeback, WireReason.Chargeback)]
    public async Task Deliver_ReversedPurchase_SendsTheStoredReason(DomainReason reason, WireReason wire)
    {
        await SeedPurchaseAndReversalAsync(reason: reason);

        await RunAsync();

        var reversed = Assert.Single(
            Folio.Received,
            received => received.Request.EventCase == HandleBillingEventRequest.EventOneofCase.Reversed
        );
        Assert.Equal(wire, reversed.Request.Reversed.Reason);
    }

    [Fact]
    public async Task Deliver_UnspecifiedReason_IsNeverSentAndStays()
    {
        await SeedPurchaseAndReversalAsync(reason: DomainReason.Unspecified);

        var run = await RunAsync();

        Assert.Equal((1, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(Folio.Received);
        Assert.Equal(ReversedType, Assert.Single(await RowsAsync()).EventType);
    }

    [Fact]
    public async Task Deliver_ProductDoesNotAck_RetriesUntilAck()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        await RunAsync();
        Clock.Advance(FirstRetry);
        Folio.Answer = ProductServer.Acknowledge;

        var run = await RunAsync();

        Assert.Equal((1, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Equal([ids[0], ids[0]], Folio.Received.Select(received => received.EventId));
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_BeforeTheRetryIsDue_DoesNotCallTheProduct()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        await RunAsync();

        var run = await RunAsync();

        Assert.Equal((0, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(Folio.Received);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 2)]
    [InlineData(4, 16)]
    [InlineData(5, 30)]
    [InlineData(1000, 30)]
    public async Task Deliver_ConsecutiveFailures_IncreasesBackoffUpToThirtyMinutes(int attempts, int minutes)
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await SetAttemptsAsync(attempts);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);

        await RunAsync();

        var row = Assert.Single(await RowsAsync());
        Assert.Equal(attempts + 1, row.Attempts);
        Assert.Equal(Clock.GetUtcNow() + TimeSpan.FromMinutes(minutes), row.NextAttemptAt);
        Assert.Null(row.LeaseId);
    }

    [Fact]
    public async Task Deliver_SameEventTwice_ProductReceivesSameEventId()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Internal);
        await RunAsync();
        Clock.Advance(FirstRetry);
        Folio.Answer = ProductServer.Acknowledge;

        await RunAsync();

        Assert.Equal(2, Folio.Received.Count);
        Assert.Single(Folio.Received.Select(received => received.EventId).Distinct());
    }

    [Fact]
    public async Task Deliver_AnotherEventIdAcknowledged_SchedulesARetry()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = (_, _) => Task.FromResult(
            new HandleBillingEventResponse { EventId = WireEventId.From(Domain.EventId.New()) }
        );

        var run = await RunAsync();

        Assert.Equal((0, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_AcknowledgementWithoutEventId_SchedulesARetry()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = (_, _) => Task.FromResult(new HandleBillingEventResponse());

        var run = await RunAsync();

        Assert.Equal((0, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(await RowsAsync());
    }

    [Theory]
    [InlineData(StatusCode.InvalidArgument)]
    [InlineData(StatusCode.Unimplemented)]
    public async Task Deliver_PermanentRejection_KeepsTheEventAndLogsAnError(StatusCode status)
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(status);

        await RunAsync();

        Assert.Single(await RowsAsync());
        var error = Assert.Single(Host.Log.Events, entry => entry.Level == LogEventLevel.Error);
        Assert.Contains(status.ToString(), error.RenderMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deliver_ProductNeverAnswers_EndsAtTheCallDeadlineAndRetries()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = async (_, context) =>
        {
            await Task.Delay(Timeout.Infinite, context.CancellationToken);

            return new HandleBillingEventResponse();
        };
        var running = RunAsync();
        await Folio.FirstReceived.WaitAsync(Patience, TestContext.Current.CancellationToken);

        Clock.Advance(CallTimeout);

        var run = await running.WaitAsync(Patience, TestContext.Current.CancellationToken);
        Assert.Equal((0, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_FirstEventOfAnOrderFails_HoldsBackTheLaterOne()
    {
        var events = await SeedPurchaseAndReversalAsync();
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);

        await RunAsync();

        Assert.Equal([events.Completed], Folio.Received.Select(received => received.EventId));
        Assert.Equal(2, (await RowsAsync()).Count);
    }

    [Fact]
    public async Task Deliver_FirstEventAwaitsItsRetry_DoesNotSendTheLaterOne()
    {
        await SeedPurchaseAndReversalAsync();
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        await RunAsync();
        Folio.Answer = ProductServer.Acknowledge;

        var run = await RunAsync();

        Assert.Equal((0, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(Folio.Received);
    }

    [Fact]
    public async Task Deliver_FirstEventAcknowledgedOnRetry_SendsBothInOrder()
    {
        var events = await SeedPurchaseAndReversalAsync();
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        await RunAsync();
        Clock.Advance(FirstRetry);
        Folio.Answer = ProductServer.Acknowledge;

        var run = await RunAsync();

        Assert.Equal(2, run.DeliveredCount);
        Assert.Equal(
            [events.Completed, events.Completed, events.Reversed],
            Folio.Received.Select(received => received.EventId)
        );
    }

    [Fact]
    public async Task Deliver_FailingOrder_DoesNotBlockOtherOrders()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 2);
        Folio.Answer = (request, context) => ProductServer.EventIdOf(request) == ids[0]
            ? ProductServer.Fail(StatusCode.Unavailable)(request, context)
            : ProductServer.Acknowledge(request, context);

        var run = await RunAsync();

        Assert.Equal((1, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Equal(ids[0], Assert.Single(await RowsAsync()).Id);
    }

    [Fact]
    public async Task Deliver_MoreThanABatch_DeliversAllInOneRun()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);

        var run = await RunAsync();

        Assert.Equal(MoreThanABatch, run.DeliveredCount);
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_ProductAcknowledgesNothingOfABatch_StopsCallingItForTheRun()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);

        var run = await RunAsync();

        Assert.Equal(Batch, run.RetryScheduledCount);
        Assert.Equal(Batch, Folio.Received.Count);
    }

    [Fact]
    public async Task Deliver_OneProductFails_TheOtherReceivesAllItsEvents()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        await SeedCompletedAsync(TestProducts.Fit, MoreThanABatch);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);

        var run = await RunAsync();

        Assert.Equal(MoreThanABatch, run.DeliveredCount);
        Assert.Equal(MoreThanABatch, Fit.Received.Count);
        Assert.All(await RowsAsync(), row => Assert.Equal(TestProducts.Folio, row.ProductId.Value));
    }

    [Fact]
    public async Task Deliver_TwoProducts_UseATokenOfTheirOwnScope()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await SeedCompletedAsync(TestProducts.Fit, 1);

        await RunAsync();

        Assert.Equal(
            [FitScope, FolioScope],
            Tokens.Forms
                .Select(form => form.Split("&scope=")[1])
                .Order(StringComparer.Ordinal)
        );
        Assert.NotEqual(Assert.Single(Folio.Received).Authorization, Assert.Single(Fit.Received).Authorization);
    }

    [Fact]
    public async Task Deliver_UnauthenticatedAnswer_EvictsTheToken()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unauthenticated);
        await RunAsync();
        Clock.Advance(FirstRetry);
        Folio.Answer = ProductServer.Acknowledge;

        await RunAsync();

        Assert.Equal(
            [$"Bearer {ProductTokenEndpoint.TokenNumber(1)}", $"Bearer {ProductTokenEndpoint.TokenNumber(2)}"],
            Folio.Received.Select(received => received.Authorization)
        );
    }

    [Fact]
    public async Task Deliver_AcknowledgedRuns_ReuseTheCachedToken()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await RunAsync();
        await SeedCompletedAsync(TestProducts.Folio, 1);

        await RunAsync();

        Assert.Single(Tokens.Forms);
    }

    [Fact]
    public async Task Deliver_ParallelRuns_SendTheEventOnce()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Folio.Answer = async (request, context) =>
        {
            await release.Task;

            return await ProductServer.Acknowledge(request, context);
        };
        var first = RunAsync();
        await Folio.FirstReceived.WaitAsync(Patience, TestContext.Current.CancellationToken);

        var second = await RunAsync();

        release.SetResult();
        var completed = await first;
        Assert.Equal((0, 1), (second.DeliveredCount, completed.DeliveredCount));
        Assert.Single(Folio.Received);
    }

    [Fact]
    public async Task Deliver_CrashAfterAcknowledgement_RedeliversTheSameEvent()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        await Postgres.ArrangeAsync(
            """
            CREATE FUNCTION test_refuse() RETURNS trigger LANGUAGE plpgsql
            AS $$ BEGIN RAISE EXCEPTION 'test crash'; END $$;
            CREATE TRIGGER test_refuse BEFORE DELETE ON outbox FOR EACH ROW EXECUTE FUNCTION test_refuse();
            """
        );
        try
        {
            await Assert.ThrowsAsync<RpcException>(RunAsync);
        }
        finally
        {
            await Postgres.ArrangeAsync("DROP FUNCTION test_refuse() CASCADE");
        }

        Clock.Advance(PastTheLease);

        var run = await RunAsync();

        Assert.Equal(1, run.DeliveredCount);
        Assert.Equal([ids[0], ids[0]], Folio.Received.Select(received => received.EventId));
        Assert.Empty(await RowsAsync());
    }

    [Fact]
    public async Task Deliver_ClaimedEvent_IsNotClaimedAgainBeforeTheLeaseExpires()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await ClaimAsync(NewLease());

        var run = await RunAsync();

        Assert.Equal((0, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Empty(Folio.Received);
    }

    [Fact]
    public async Task Deliver_ExpiredLease_IsClaimedAgain()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await ClaimAsync(NewLease());
        Clock.Advance(PastTheLease);

        var run = await RunAsync();

        Assert.Equal(1, run.DeliveredCount);
    }

    [Fact]
    public async Task Deliver_StaleHolderAfterAnotherClaim_CannotRemoveTheEvent()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var stale = NewLease();
        await ClaimAsync(stale);
        Clock.Advance(PastTheLease);
        var current = NewLease();
        await ClaimAsync(current);

        var removed = await InTransactionAsync((outbox, token) =>
            outbox.RemoveAsync(ids[0], stale.Id, Clock.GetUtcNow(), token)
        );

        Assert.False(removed);
        Assert.Equal(current.Id, Assert.Single(await RowsAsync()).LeaseId);
    }

    [Fact]
    public async Task Deliver_StaleHolderAfterAnotherClaim_CannotRescheduleTheEvent()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var stale = NewLease();
        await ClaimAsync(stale);
        Clock.Advance(PastTheLease);
        var current = NewLease();
        await ClaimAsync(current);

        var rescheduled = await InTransactionAsync((outbox, token) =>
            outbox.RescheduleAsync(ids[0], stale.Id, Clock.GetUtcNow(), Clock.GetUtcNow() + FirstRetry, token)
        );

        Assert.False(rescheduled);
        var row = Assert.Single(await RowsAsync());
        Assert.Equal((current.Id, 0), (row.LeaseId!.Value, row.Attempts));
    }

    [Theory]
    [InlineData("remove")]
    [InlineData("reschedule")]
    [InlineData("release")]
    public async Task Settle_LeaseExpiresWhileWaitingForLock_LeavesRowUnchanged(string operation)
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var lease = NewLease();
        await ClaimAsync(lease);
        await using var scope = Postgres.CreateScope();
        var blocker = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await blocker.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await blocker.Set<OutboxRow>().Where(row => row.Id == ids[0]).ForUpdate().Select(row => row.Id)
            .SingleAsync(TestContext.Current.CancellationToken);
        var blockerPid = ((NpgsqlConnection)blocker.Database.GetDbConnection()).ProcessID;
        using var timeout = new CancellationTokenSource(Patience);
        var settled = InTransactionAsync((outbox, token) => operation switch
        {
            "remove" => outbox.RemoveAsync(ids[0], lease.Id, lease.Now, token),
            "reschedule" => outbox.RescheduleAsync(ids[0], lease.Id, lease.Now, lease.Until + FirstRetry, token),
            "release" => outbox.ReleaseAsync(ids[0], lease.Id, lease.Now, token),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        });
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(20));
        try
        {
            var waiting = blocker.Database.SqlQuery<bool>(
                $"""
                 SELECT EXISTS (SELECT 1 FROM pg_stat_activity WHERE {blockerPid} = ANY(pg_blocking_pids(pid)))
                 AS "Value"
                 """
            );
            while (!await waiting.SingleAsync(timeout.Token))
                await timer.WaitForNextTickAsync(timeout.Token);

            Clock.Advance(PastTheLease);
        }
        finally
        {
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        var result = await settled.WaitAsync(timeout.Token);

        Assert.False(result);
        var row = Assert.Single(await RowsAsync());
        Assert.Equal(lease.Id, row.LeaseId);
        Assert.Equal(lease.Until, row.NextAttemptAt);
        Assert.Equal(0, row.Attempts);
    }

    [Fact]
    public async Task RemoveAsync_ExpiredLeaseWithoutANewClaim_ReturnsFalse()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var lease = NewLease();
        await ClaimAsync(lease);
        Clock.Advance(PastTheLease);

        var removed = await InTransactionAsync((outbox, token) =>
            outbox.RemoveAsync(ids[0], lease.Id, Clock.GetUtcNow(), token)
        );

        Assert.False(removed);
        Assert.Single(await RowsAsync());
    }

    [Fact]
    public async Task RescheduleAsync_ExpiredLeaseWithoutANewClaim_ReturnsFalse()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var lease = NewLease();
        await ClaimAsync(lease);
        Clock.Advance(PastTheLease);

        var rescheduled = await InTransactionAsync((outbox, token) =>
            outbox.RescheduleAsync(ids[0], lease.Id, Clock.GetUtcNow(), Clock.GetUtcNow() + FirstRetry, token)
        );

        Assert.False(rescheduled);
        Assert.Equal(0, Assert.Single(await RowsAsync()).Attempts);
    }

    [Fact]
    public async Task ReleaseAsync_ExpiredLeaseWithoutANewClaim_ReturnsFalse()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var lease = NewLease();
        await ClaimAsync(lease);
        Clock.Advance(PastTheLease);

        var released = await InTransactionAsync((outbox, token) =>
            outbox.ReleaseAsync(ids[0], lease.Id, Clock.GetUtcNow(), token)
        );

        Assert.False(released);
        Assert.Equal(lease.Id, Assert.Single(await RowsAsync()).LeaseId);
    }

    [Fact]
    public async Task Deliver_ProductWithoutEndpoint_KeepsTheEventAndLogsIt()
    {
        await SeedCompletedAsync(UnconfiguredProduct, 1);

        var run = await RunAsync();

        Assert.Equal((0, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Single(await RowsAsync());
        var warning = Assert.Single(Host.Log.Events, entry => entry.Level == LogEventLevel.Warning);
        Assert.Contains(UnconfiguredProduct, warning.RenderMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deliver_OldUndeliveredEvent_LogsItsAge()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unavailable);
        Clock.Advance(PastTheStuckThreshold);

        await RunAsync();

        var stuck = Assert.Single(
            Host.Log.Events,
            entry => entry.MessageTemplate.Text.StartsWith(StuckMessage, StringComparison.Ordinal)
        );
        Assert.Equal(
            PastTheStuckThreshold.TotalSeconds.ToString(CultureInfo.InvariantCulture),
            stuck.Properties[AgeProperty].ToString()
        );
    }

    [Fact]
    public async Task Deliver_FailedAndDeliveredEvents_LogNoSecretsAccountsOrAddresses()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await SeedCompletedAsync(TestProducts.Fit, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unauthenticated);

        await RunAsync();

        var log = string.Join(
            '\n',
            Host.Log.Events.Select(entry =>
                $"{entry.RenderMessage()} {string.Join(' ', entry.Properties.Values)} {entry.Exception}"
            )
        );
        Assert.Contains(NotAcknowledged, log, StringComparison.Ordinal);
        Assert.DoesNotContain(ClientSecret, log, StringComparison.Ordinal);
        Assert.DoesNotContain(TokenPrefix, log, StringComparison.Ordinal);
        Assert.DoesNotContain(Buyer.ToString(), log, StringComparison.Ordinal);
        Assert.DoesNotContain(Folio.Address, log, StringComparison.Ordinal);
        Assert.DoesNotContain(ProductDetail, log, StringComparison.Ordinal);
    }

    private EventLease NewLease()
    {
        var now = Clock.GetUtcNow();

        return new EventLease(new LeaseId(Guid.CreateVersion7()), now, now + LeaseLength);
    }

    private Task ClaimAsync(EventLease lease) =>
        InTransactionAsync((outbox, token) =>
            outbox.ClaimDueAsync(new ProductId(TestProducts.Folio), lease, Batch, token)
        );
}
