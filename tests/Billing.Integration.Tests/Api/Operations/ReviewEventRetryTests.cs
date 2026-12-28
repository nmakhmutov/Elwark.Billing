using Billing.Application.Payments;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using DomainEventId = Billing.Domain.EventId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class ReviewEventRetryTests(PostgresFixture postgres) : ReviewEventsTest(postgres)
{
    private const string RetryMessage = "returned to the processing queue";
    private const int InvalidNanos = -1;

    [Fact]
    public async Task RetryReviewEvent_EventInReview_ReturnsItToTheQueue()
    {
        var row = await UnknownCheckoutAsync();
        await ExecuteAsync("UPDATE provider_events SET attempts = 7");
        Clock.Advance(Step);

        await RetryAsync(row);

        var queued = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Pending, queued.Status);
        Assert.Null(queued.ReviewReason);
        Assert.Null(queued.ProcessedAt);
        Assert.Equal(0, queued.Attempts);
        Assert.Equal(Clock.GetUtcNow(), queued.NextAttemptAt);
        Assert.Null(queued.LeaseId);
    }

    [Fact]
    public async Task RetryReviewEvent_OrderConflictWithoutRejection_ReturnsToQueue()
    {
        var other = await OpenAsync("request-other");
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await DeliverAsync(Refunded(other));
        var conflict = await EventAsync("refunded-1");
        Assert.Equal(ReviewReason.ProviderOrderConflict, conflict.ReviewReason);

        await RetryAsync(conflict);

        var queued = await EventAsync("refunded-1");
        Assert.Equal(ProviderEventStatus.Pending, queued.Status);
        Assert.Null(queued.ReviewReason);
    }

    [Fact]
    public async Task RetryReviewEvent_EventInReview_LogsTheStoredEventId()
    {
        var row = await UnknownCheckoutAsync();

        await RetryAsync(row);

        var entry = Assert.Single(
            Host.Log.Events,
            candidate => candidate.RenderMessage().Contains(RetryMessage, StringComparison.Ordinal)
        );
        Assert.Equal(LogEventLevel.Information, entry.Level);
        Assert.Contains(row.Id.ToString(), entry.RenderMessage(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task RetryReviewEvent_ExhaustedPayment_CompletesItOnce()
    {
        var row = await ExhaustedPaymentAsync();
        await RetryAsync(row);

        await ProcessAsync();

        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        Assert.Equal(ProviderEventStatus.Processed, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task RetryReviewEvent_SecondPayment_ReturnsToReviewAndPaysNothing()
    {
        var row = await SecondPaymentAsync();
        await RetryAsync(row);

        await ProcessAsync();

        Assert.Equal(ReviewReason.SecondPayment, (await EventAsync("paid-2")).ReviewReason);
        Assert.Single(await OrdersAsync());
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task RetryReviewEvent_QuoteMismatch_ReturnsToReviewAndPaysNothing()
    {
        var row = await QuoteMismatchAsync();
        await RetryAsync(row);

        await ProcessAsync();

        var reviewed = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, reviewed.Status);
        Assert.Equal(ReviewReason.QuoteMismatch, reviewed.ReviewReason);
        Assert.Empty(await OrdersAsync());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task RetryReviewEvent_ExhaustedReversal_ReversesTheOrderOnce()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        var broken = await BreakOutboxAsync();
        await DeliverAsync(Refunded(checkout));
        await MakeDueAsync(LastFailures);
        await ProcessAsync();
        await broken.DisposeAsync();
        await RetryAsync(await EventAsync("refunded-1"));

        await ProcessAsync();

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-1")).Status);
    }

    [Fact]
    public async Task RetryReviewEvent_ReversalWithoutItsPayment_IsHeldAndReturnsToReview()
    {
        var row = await UnreceivedReversalAsync();
        await RetryAsync(row);
        await ProcessAsync();

        await ProcessAsync();

        var reviewed = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, reviewed.Status);
        Assert.Equal(ReviewReason.PaymentNotReceived, reviewed.ReviewReason);
    }

    [Fact]
    public async Task RetryReviewEvent_CorruptedValues_IsSetAsideAsUnreadableByTheWorker()
    {
        var row = await UnknownCheckoutAsync();
        await ExecuteAsync("UPDATE provider_events SET currency = 'x'");
        await RetryAsync(row);

        await ProcessAsync();

        Assert.Equal(ReviewReason.Unreadable, Assert.Single(await ReasonsAsync()));
    }

    [Fact]
    public async Task RetryReviewEvent_ConfirmationExpiresWaitingForEventLock_DeniesWithoutChangingEvent()
    {
        var row = await UnknownCheckoutAsync();
        await using var blocker = await HoldEventAsync(row.Id);
        var rejected = RefusalAsync(Retry(row));
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(TimeSpan.FromSeconds(121));
        await blocker.CommitAsync();

        var error = await rejected;

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal("WRITE_OPERATOR_DENIED", DetailOf(error).Code);
        await AssertStillInReviewAsync(row);
    }

    [Fact]
    public async Task RetryReviewEvent_TokenExpiresWaitingForEventLock_DeniesWithoutChangingEvent()
    {
        Clock.SetUtcNow(TimeProvider.System.UtcNow);
        var row = await UnknownCheckoutAsync();
        var token = TestTokens.Staff(verifiedAt: Clock.UtcNow);
        token.Expires = Clock.UtcNow.AddMinutes(1).UtcDateTime;
        await using var blocker = await HoldEventAsync(row.Id);
        var rejected = Assert.ThrowsAsync<RpcException>(() =>
            Operations.RetryReviewEventAsync(Retry(row), Host.Call(token)).ResponseAsync);
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await blocker.CommitAsync();

        var error = await rejected;

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal("WRITE_OPERATOR_DENIED", DetailOf(error).Code);
        await AssertStillInReviewAsync(row);
    }

    [Fact]
    public async Task RetryReviewEvent_TwoConcurrentRetries_OnlyOneSucceeds()
    {
        var row = await UnknownCheckoutAsync();
        await using var blocker = await HoldEventAsync(row.Id);
        var first = StatusOfRetryAsync(row);
        var second = StatusOfRetryAsync(row);
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        var statuses = await Task.WhenAll(first, second);

        Assert.Equal([StatusCode.OK, StatusCode.Aborted], statuses.Order());
    }

    [Fact]
    public async Task RetryReviewEvent_BehindAPaymentResolvingTheReversal_ReturnsAborted()
    {
        var checkout = await OpenAsync();
        var row = await UnreceivedReversalAsync(checkout);
        await using var blocker = await HoldEventAsync(row.Id);
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);
        var retry = StatusOfRetryAsync(row);
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        await payment;

        Assert.Equal(StatusCode.Aborted, await retry);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-1")).Status);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task RetryReviewEvent_AheadOfAPaymentResolvingTheReversal_EndsReversedOnce()
    {
        var checkout = await OpenAsync();
        var row = await UnreceivedReversalAsync(checkout);
        await using var blocker = await HoldEventAsync(row.Id);
        var retry = StatusOfRetryAsync(row);
        await Postgres.WaitUntilBlockedAsync(1);
        var payment = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(2);

        await blocker.CommitAsync();
        await payment;

        Assert.Equal(StatusCode.OK, await retry);
        Assert.Equal(ProviderEventStatus.Processed, (await EventAsync("refunded-1")).Status);
        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task RetryReviewEvent_ProcessedEvent_ReturnsFailedPrecondition()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        var request = Retry(Assert.Single(await EventsAsync()));

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("EVENT_NOT_IN_REVIEW", DetailOf(error).Code);
        Assert.Equal(ProviderEventStatus.Processed, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task RetryReviewEvent_AlreadyRetriedEvent_ReturnsFailedPrecondition()
    {
        var row = await UnknownCheckoutAsync();
        await RetryAsync(row);

        var error = await RefusalAsync(Retry(row));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("EVENT_NOT_IN_REVIEW", DetailOf(error).Code);
    }

    [Fact]
    public async Task RetryReviewEvent_UnreadableEvent_ReturnsFailedPrecondition()
    {
        await UnknownCheckoutAsync();
        await ExecuteAsync($"UPDATE provider_events SET review_reason = {(int)ReviewReason.Unreadable}");

        var error = await RefusalAsync(Retry(Assert.Single(await EventsAsync())));

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("EVENT_UNREADABLE", DetailOf(error).Code);
        Assert.Equal(ProviderEventStatus.Review, Assert.Single(await EventsAsync()).Status);
    }

    [Theory]
    [InlineData("processed_at = NULL")]
    [InlineData("processed_at = '20000-01-01'")]
    [InlineData("processed_at = '0044-03-15 BC'")]
    [InlineData("processed_at = 'infinity'")]
    [InlineData("processed_at = '-infinity'")]
    public async Task RetryReviewEvent_UnreadableSetAsideTime_ReturnsFailedPrecondition(string assignment)
    {
        var row = await UnknownCheckoutAsync();
        var request = Retry(row);
        await ExecuteAsync($"UPDATE provider_events SET {assignment}");

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("EVENT_UNREADABLE", DetailOf(error).Code);
    }

    [Fact]
    public async Task RetryReviewEvent_UnknownEvent_ReturnsNotFound()
    {
        var request = new RetryReviewEventRequest
        {
            EventId = EventId.From(DomainEventId.New()),
            UpdatedAt = Timestamp.FromDateTimeOffset(Clock.GetUtcNow())
        };

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        Assert.Equal("EVENT_NOT_FOUND", DetailOf(error).Code);
    }

    [Fact]
    public async Task RetryReviewEvent_StaleUpdatedAt_ReturnsAborted()
    {
        var row = await UnknownCheckoutAsync();
        var request = Retry(row);
        request.UpdatedAt = Timestamp.FromDateTimeOffset(row.ProcessedAt!.Value.AddMicroseconds(-1));

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.Equal("CONCURRENT_UPDATE", DetailOf(error).Code);
        Assert.Equal(ProviderEventStatus.Review, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task RetryReviewEvent_UpdatedAtFinerThanStored_Succeeds()
    {
        var row = await UnknownCheckoutAsync();
        var request = Retry(row);
        request.UpdatedAt.Nanos += 999;

        await Operations.RetryReviewEventAsync(request, Admin);

        Assert.Equal(ProviderEventStatus.Pending, Assert.Single(await EventsAsync()).Status);
    }

    [Fact]
    public async Task RetryReviewEvent_MissingEventId_ReturnsInvalidArgument()
    {
        var request = new RetryReviewEventRequest { UpdatedAt = Timestamp.FromDateTimeOffset(Clock.GetUtcNow()) };

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("event_id", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Fact]
    public async Task RetryReviewEvent_MissingUpdatedAt_ReturnsInvalidArgument()
    {
        var request = new RetryReviewEventRequest { EventId = EventId.From(DomainEventId.New()) };

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("updated_at", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Fact]
    public async Task RetryReviewEvent_InvalidUpdatedAt_ReturnsInvalidArgument()
    {
        var request = new RetryReviewEventRequest
        {
            EventId = EventId.From(DomainEventId.New()),
            UpdatedAt = new Timestamp { Nanos = InvalidNanos }
        };

        var error = await RefusalAsync(request);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("updated_at", Assert.Single(DetailOf(error).Violations).Field);
    }

    private async Task AssertStillInReviewAsync(ProviderEventRow original)
    {
        var current = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, current.Status);
        Assert.Equal(original.ReviewReason, current.ReviewReason);
        Assert.Equal(original.ProcessedAt, current.ProcessedAt);
        Assert.Equal(original.Attempts, current.Attempts);
        Assert.Equal(original.NextAttemptAt, current.NextAttemptAt);
        Assert.DoesNotContain(
            Host.Log.Events,
            entry => entry.RenderMessage().Contains(RetryMessage, StringComparison.Ordinal)
        );
    }

    private async Task<ProviderEventRow> ExhaustedPaymentAsync()
    {
        var checkout = await OpenAsync();
        await using var broken = await BreakOutboxAsync();
        await DeliverAsync(Paid(checkout));
        await MakeDueAsync(LastFailures);
        await ProcessAsync();

        return Assert.Single(await EventsAsync());
    }

    private async Task<IReadOnlyList<ReviewReason?>> ReasonsAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var reasons = await context.Set<ProviderEventRow>()
            .Select(row => row.ReviewReason)
            .ToListAsync(TestContext.Current.CancellationToken);

        return reasons;
    }

    private async Task<StatusCode> StatusOfRetryAsync(ProviderEventRow row)
    {
        using var call = Operations.RetryReviewEventAsync(Retry(row), Admin);
        try
        {
            await call.ResponseAsync;

            return StatusCode.OK;
        }
        catch (RpcException exception)
        {
            return exception.StatusCode;
        }
    }

    private Task<BlockingTransaction> HoldEventAsync(DomainEventId id) =>
        BlockingTransaction.StartAsync(
            Postgres,
            async (context, token) => await context.Set<ProviderEventRow>()
                .Where(row => row.Id == id)
                .ForUpdate()
                .ToListAsync(token)
        );
}
