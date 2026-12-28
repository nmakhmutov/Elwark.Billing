using System.Data.Common;
using Billing.Application.Delivery.DeliverBillingEvents;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Infrastructure.Repositories;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using EventId = Billing.Domain.EventId;
using ReversalReason = Billing.Domain.Orders.ReversalReason;

namespace Billing.Integration.Tests.Delivery;

public sealed class DeliveryIsolationTests(PostgresFixture postgres) : DeliveryTest(postgres)
{
    private const int Batch = 10;
    private const int MoreThanABatch = 11;
    private const int RunLimit = 100;
    private const int MoreThanARun = 105;
    private const string NotContactedMessage = "was not contacted";
    private const string UnreadableMessage = "cannot be read";

    private static readonly TimeSpan FirstRetry = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task Claim_ReadableBatch_LoadsAllPayloadsInOneQuery()
    {
        await SeedCompletedAsync(TestProducts.Folio, Batch);
        var commands = new CommandCounter();
        using var settings = PostgresConnectionSettings.Create(Postgres.ConnectionString, null, false);
        await using var dataSource = settings.CreateDataSource();
        var options = new DbContextOptionsBuilder<BillingDbContext>();
        options.UseBillingPersistence(dataSource).AddInterceptors(commands);
        await using var context = new BillingDbContext(options.Options);
        await using var transaction = await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        var now = Clock.GetUtcNow();
        var lease = new EventLease(new LeaseId(Guid.CreateVersion7()), now, now.AddMinutes(1));
        var repository = new OutboxRepository(context, Clock);

        var result = await repository.ClaimDueAsync(
            new ProductId(TestProducts.Folio), lease, Batch, TestContext.Current.CancellationToken
        );

        Assert.Equal(Batch, result.Readable.Count);
        Assert.Empty(result.Unreadable);
        Assert.Equal(3, commands.Count);
    }

    [Theory]
    [InlineData("payload = jsonb_set(payload, ARRAY['$type'], '\"purchase_renamed\"')")]
    [InlineData("payload = payload - '$type'")]
    [InlineData("payload = jsonb_set(payload, ARRAY['Currency'], '\"EURO\"')")]
    [InlineData("payload = jsonb_set(payload, ARRAY['Attributes'], 'null')")]
    [InlineData("payload = jsonb_set(payload, ARRAY['AmountMinor'], '\"many\"')")]
    [InlineData("payload = 'null'")]
    [InlineData("event_type = 'purchase_renamed'")]
    public async Task Deliver_UnreadableRow_PostponesItAndDeliversTheOthers(string corruption)
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 3);
        await CorruptAsync(ids[0], corruption);

        var run = await RunAsync();

        Assert.Equal((2, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Equal(
            ids.Skip(1).Order(EventIdOrder),
            Folio.Received.Select(received => received.EventId).Order(EventIdOrder)
        );
        Assert.Equal(1, await CountAsync(ids[0], Clock.GetUtcNow() + FirstRetry));
    }

    [Fact]
    public async Task Deliver_UnreadableRow_LogsAnErrorWithTheEventAndOrder()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 1);
        var orderId = Assert.Single(await RowsAsync()).OrderId;
        await CorruptAsync(ids[0], "event_type = 'purchase_renamed'");

        await RunAsync();

        var error = Assert.Single(Logged(LogEventLevel.Error));
        Assert.Contains(UnreadableMessage, error, StringComparison.Ordinal);
        Assert.Contains(ids[0].ToString(), error, StringComparison.Ordinal);
        Assert.Contains(orderId.ToString(), error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deliver_UnreadableFirstEventOfAnOrder_HoldsBackTheLaterOne()
    {
        var events = await SeedPurchaseAndReversalAsync();
        await CorruptAsync(events.Completed, "payload = 'null'");
        await SeedCompletedAsync(TestProducts.Fit, 1);

        var run = await RunAsync();

        Assert.Equal((1, 1), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Empty(Folio.Received);
        Assert.Single(Fit.Received);
    }

    [Fact]
    public async Task Deliver_AWholeBatchUnreadable_GoesOnToTheNextEvents()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        await ExecuteAsync($"UPDATE outbox SET payload = 'null' WHERE id <> '{ids[^1].Value}'");

        var run = await RunAsync();

        Assert.Equal((1, Batch), (run.DeliveredCount, run.RetryScheduledCount));
    }

    [Fact]
    public async Task Deliver_TokenUnavailableForOneProduct_ReleasesItsEventsAndDeliversTheOther()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        await SeedCompletedAsync(TestProducts.Fit, 1);
        Tokens.RefusedScope = FolioScope;

        var run = await RunAsync();

        Assert.Equal((1, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Empty(Folio.Received);
        var row = Assert.Single(await RowsAsync());
        Assert.Equal((0, Clock.GetUtcNow()), (row.Attempts, row.NextAttemptAt));
        Assert.Null(row.LeaseId);
    }

    [Fact]
    public async Task Deliver_TokenUnavailable_ReportsItOncePerRun()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        Tokens.RefusedScope = FolioScope;

        await RunAsync();

        var warning = Assert.Single(Logged(LogEventLevel.Warning));
        Assert.Contains(NotContactedMessage, warning, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deliver_TokenAvailableAgain_DeliversOnTheNextRun()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Tokens.RefusedScope = FolioScope;
        await RunAsync();
        Tokens.RefusedScope = null;

        var run = await RunAsync();

        Assert.Equal(1, run.DeliveredCount);
    }

    [Fact]
    public async Task Deliver_UnauthenticatedAnswer_DoesNotGrowTheBackoff()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.Unauthenticated);

        await RunAsync();

        var row = Assert.Single(await RowsAsync());
        Assert.Equal((0, Clock.GetUtcNow()), (row.Attempts, row.NextAttemptAt));
        Assert.Null(row.LeaseId);
    }

    [Fact]
    public async Task Deliver_EveryAnswerUnauthenticated_CallsOneBatchPerRun()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        Folio.Answer = ProductServer.Fail(StatusCode.Unauthenticated);

        var run = await RunAsync();

        Assert.Equal(Batch, run.RetryScheduledCount);
        Assert.Equal(Batch, Folio.Received.Count);
    }

    [Fact]
    public async Task Deliver_PermissionDeniedAnswer_EvictsTheToken()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        Folio.Answer = ProductServer.Fail(StatusCode.PermissionDenied);
        await RunAsync();
        Clock.Advance(FirstRetry);
        Folio.Answer = ProductServer.Acknowledge;

        await RunAsync();

        Assert.Equal(2, Tokens.Forms.Count);
    }

    [Fact]
    public async Task Deliver_MoreThanARunOfEvents_StopsAtThePerProductCap()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanARun);

        var run = await RunAsync();

        Assert.Equal(RunLimit, run.DeliveredCount);
        Assert.Equal(MoreThanARun - RunLimit, (await RowsAsync()).Count);
    }

    [Fact]
    public async Task Deliver_RunBudgetSpentDuringABatch_ClaimsNoFurtherBatch()
    {
        await SeedCompletedAsync(TestProducts.Folio, MoreThanABatch);
        var calls = 0;
        Folio.Answer = async (request, context) =>
        {
            if (Interlocked.Increment(ref calls) == Batch)
            {
                await WaitForRowsAsync(MoreThanABatch - Batch + 1);
                Clock.Advance(RunBudget);
            }

            return await ProductServer.Acknowledge(request, context);
        };

        var run = await RunAsync();

        Assert.Equal(Batch - 1, run.DeliveredCount);
        Assert.Equal(Batch, Folio.Received.Count);
        Assert.Equal(MoreThanABatch - Batch + 1, (await RowsAsync()).Count);
    }

    [Fact]
    public async Task Deliver_CallerCancelsMidBatch_KeepsTheUnansweredEventLeased()
    {
        var ids = await SeedCompletedAsync(TestProducts.Folio, 2);
        var secondReceived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Folio.Answer = async (request, context) =>
        {
            if (ProductServer.EventIdOf(request) == ids[1])
            {
                secondReceived.SetResult();
                await Task.Delay(Timeout.Infinite, context.CancellationToken);
            }

            return await ProductServer.Acknowledge(request, context);
        };
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var running = sender.Send(new DeliverBillingEventsCommand(), caller.Token).AsTask();
        try
        {
            await secondReceived.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
            await WaitForRowsAsync(1);
            Assert.Equal(ids[1], Assert.Single(await RowsAsync()).Id);
        }
        finally
        {
            await caller.CancelAsync();
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        var row = Assert.Single(await RowsAsync());
        Assert.Equal((ids[1], 0), (row.Id, row.Attempts));
        Assert.NotNull(row.LeaseId);
    }

    [Fact]
    public async Task Deliver_ReversalInsertedWhileTheCompletionIsBeingClaimed_SendsNeither()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        var completed = Assert.Single(await RowsAsync());
        var now = Clock.GetUtcNow();
        var lease = new EventLease(new LeaseId(Guid.CreateVersion7()), now, now + FirstRetry);

        var run = await InTransactionAsync(async (outbox, token) =>
        {
            await outbox.ClaimDueAsync(completed.ProductId, lease, Batch, token);
            await AddReversalAsync(completed.ProductId, completed.OrderId);

            return await RunAsync();
        });

        Assert.Equal((0, 0), (run.DeliveredCount, run.RetryScheduledCount));
        Assert.Empty(Folio.Received);
        Assert.Equal(2, (await RowsAsync()).Count);
    }

    [Fact]
    public async Task Deliver_UncommittedReversalInsert_SendsOnlyTheCompletion()
    {
        await SeedCompletedAsync(TestProducts.Folio, 1);
        var completed = Assert.Single(await RowsAsync());
        await using var insert = await BlockingTransaction.StartAsync(
            Postgres,
            async (context, token) =>
            {
                context.Add(Reversal(completed.ProductId, completed.OrderId));
                await context.SaveChangesAsync(token);
            }
        );

        var run = await RunAsync();

        await insert.CommitAsync();
        Assert.Equal(1, run.DeliveredCount);
        Assert.Equal(
            HandleBillingEventRequest.EventOneofCase.Completed,
            Assert.Single(Folio.Received).Request.EventCase
        );
        Assert.Single(await RowsAsync());
    }

    private static Comparer<EventId> EventIdOrder { get; } =
        Comparer<EventId>.Create((left, right) => left.Value.CompareTo(right.Value));

    private OutboxRow Reversal(ProductId product, OrderId order)
    {
        var payload = new PurchaseReversedPayload(EventId.New(), order, ReversalReason.Refund, Clock.GetUtcNow());

        return OutboxRow.From(product, payload, Clock.GetUtcNow());
    }

    private async Task AddReversalAsync(ProductId product, OrderId order)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.Add(Reversal(product, order));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task<int> CountAsync(EventId id, DateTimeOffset nextAttemptAt)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        return await context.Set<OutboxRow>()
            .Where(row => row.Id == id)
            .Where(row => row.Attempts == 1 && row.LeaseId == null && row.NextAttemptAt == nextAttemptAt)
            .CountAsync(TestContext.Current.CancellationToken);
    }
    private sealed class CommandCounter : DbCommandInterceptor
    {
        public int Count { get; private set; }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default
        )
        {
            Count++;

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            Count++;

            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
