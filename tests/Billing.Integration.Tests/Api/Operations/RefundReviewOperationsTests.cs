using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Grpc.Core;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Attempt = Billing.Domain.Orders.ManualRefundAttempt;
using DomainOrder = Billing.Domain.Orders.Order;
using DomainReason = Billing.Domain.Orders.ManualRefundReason;
using DomainReview = Billing.Domain.Orders.RefundReviewReason;
using PageRequest = Elwark.Contracts.Common.V1.PageRequest;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class RefundReviewOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private const string Original = "Approved for account 42";
    private const string Explanation = "Verified for account 42";
    private static readonly AccountId Operator = new(1234);

    [Fact]
    public async Task RequestRefundCheck_BeforeReviewThreshold_ReadsWithoutIssuingPayment()
    {
        var order = await PendingAsync();
        var before = await PendingRefundAsync(order);
        var page = await Operations.ListRefundReviewsAsync(new ListRefundReviewsRequest(), Viewer);
        Assert.Empty(page.Refunds);
        Assert.Equal(RefundAttemptStatus.Unknown, before.AttemptStatus);
        Assert.Null(before.LastCheckAt);

        await Operations.RequestRefundCheckAsync(new RequestRefundCheckRequest { Attempt = before.Attempt }, Admin);

        var after = await PendingRefundAsync(order);
        Assert.Equal(RefundCheckStatus.Waiting, after.CheckStatus);
        Assert.Equal(before.RequestedAt, after.RequestedAt);
        Assert.Equal(before.NextCheckAt, after.NextCheckAt);
        Assert.NotEqual(before.Attempt.UpdatedAt, after.Attempt.UpdatedAt);
        Assert.Equal(Clock.UtcNow, after.LastCheckAt.ToDateTimeOffset());
        Assert.False(after.HasReviewReason);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Empty(await db.Set<FakeRefund>().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ListRefundReviews_TiedRequestTimes_UsesOrderIdAndIncludesExactThreshold()
    {
        var first = await PendingAsync(ageHours: 24);
        var checkout = await OpenAsync("second-order");
        await DeliverAsync(Event("paid", checkout, "paid-2", "order-2"));
        var second = (await OrdersAsync()).Single(item => item.Id != first).Id;
        await RecordAttemptAsync(second, 24, false, false);
        var request = new ListRefundReviewsRequest { Page = new PageRequest { Limit = 1 } };
        var firstPage = await Operations.ListRefundReviewsAsync(request, Viewer);
        request.Page.Token = firstPage.NextToken;

        var secondPage = await Operations.ListRefundReviewsAsync(request, Viewer);

        var expected = new[] { first, second }.OrderBy(id => id.Value).Select(WireOrder);
        var one = Assert.Single(firstPage.Refunds);
        var two = Assert.Single(secondPage.Refunds);
        Assert.Equal(expected, [one.Attempt.OrderId, two.Attempt.OrderId]);
        Assert.False(secondPage.HasNextToken);
        Assert.Equal(CatalogSeeding.BasePrice, one.AmountMinor);
        Assert.Equal("EUR", one.Currency);
        Assert.Equal(Fake, two.ProviderId.Value);
    }

    [Fact]
    public async Task ConfirmRefundResult_MatchingProofInReview_PersistsConfirmationAndOneReversal()
    {
        var order = await PendingAsync(proof: true, review: true);
        var page = await Operations.ListRefundReviewsAsync(new ListRefundReviewsRequest(), Viewer);
        var item = Assert.Single(page.Refunds);
        Assert.Equal(RefundReviewReason.AmountMismatch, item.ReviewReason);
        Assert.Equal(ProviderOrder, item.ProviderOrderId);
        Assert.Null(item.NextCheckAt);
        var request = Confirmation(order, item.Attempt);

        await Operations.ConfirmRefundResultAsync(request, Admin);

        var result = await Operations.GetOrderAsync(new GetOrderRequest { OrderId = WireOrder(order) }, Viewer);
        Assert.Null(result.PendingRefund);
        Assert.Equal("reversed", result.Order.Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        var attempt = await AttemptAsync();
        Assert.Equal(Original, attempt.Reason.Value);
        Assert.Equal("Verified for account #", attempt.ConfirmationReason!.Value);
        Assert.Equal(Operator, attempt.ConfirmedBy);
        Assert.Equal(request.ProviderConfirmationId, attempt.ConfirmationId!.Value.Value);
        Assert.Equal(Clock.UtcNow, attempt.ConfirmedAt);
        Assert.DoesNotContain(
            Host.Log.Events,
            entry => entry.RenderMessage().Contains(Explanation, StringComparison.Ordinal)
        );
        Assert.DoesNotContain(Host.Log.Events, entry => entry.RenderMessage().Contains(
            request.ProviderConfirmationId,
            StringComparison.Ordinal
        ));
    }

    [Fact]
    public async Task ConfirmRefundResult_RemovedBuyer_ClearsReferencesWithoutDelivery()
    {
        var id = await PendingAsync(proof: true);
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var command = new ReceiveAccountDeletedCommand(EventId.New(), new AccountId(Account), Clock.UtcNow);
            await sender.Send(command, TestContext.Current.CancellationToken);
        }
        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
        var refund = await PendingRefundAsync(id);

        await Operations.ConfirmRefundResultAsync(Confirmation(id, refund.Attempt), Admin);

        Clock.Advance(TimeSpan.FromMinutes(2));
        await Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
        var attempt = await AttemptAsync();
        Assert.Equal("Approved for account #", attempt.Reason.Value);
        Assert.Equal("Verified for account #", attempt.ConfirmationReason!.Value);
        Assert.Equal(Operator, attempt.ConfirmedBy);
        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
        Assert.Empty(await OutboxAsync());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConfirmRefundResult_MissingOrWrongIdentifier_KeepsPaymentBlocked(bool wrongId)
    {
        var order = await PendingAsync(proof: wrongId);
        var before = await PendingRefundAsync(order);
        var request = Confirmation(order, before.Attempt);
        if (wrongId)
            request.ProviderConfirmationId = "another-payment";

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.ConfirmRefundResultAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Null((await AttemptAsync()).ConfirmationId);
        var pending = await PendingRefundAsync(order);
        Assert.Equal(before.RequestedAt, pending.RequestedAt);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task ConfirmRefundResult_TwoOperators_OnlyOneCommits()
    {
        var order = await PendingAsync(proof: true);
        var before = await PendingRefundAsync(order);
        var request = Confirmation(order, before.Attempt);

        var results = await Task.WhenAll(TryConfirmAsync(request), TryConfirmAsync(request));

        Assert.Contains(StatusCode.OK, results);
        Assert.Contains(StatusCode.Aborted, results);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        Assert.NotNull((await AttemptAsync()).ConfirmationId);
    }

    [Fact]
    public async Task RequestRefundCheck_WrongSequence_ReturnsAborted()
    {
        var order = await PendingAsync(proof: true);
        var pending = await PendingRefundAsync(order);
        pending.Attempt.Sequence++;
        var request = new RequestRefundCheckRequest { Attempt = pending.Attempt };

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.RequestRefundCheckAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.Null((await PendingRefundAsync(order)).LastCheckAt);
    }

    [Theory]
    [InlineData("bad@reason", "provider-confirmation")]
    [InlineData(" ", "provider-confirmation")]
    [InlineData("Approved", "https://example.test/receipt")]
    [InlineData("Approved", "")]
    public async Task ConfirmRefundResult_InvalidInput_ReturnsInvalidArgument(string reason, string id)
    {
        var order = await PendingAsync(proof: true);
        var pending = await PendingRefundAsync(order);
        var request = Confirmation(order, pending.Attempt);
        request.Reason = reason;
        request.ProviderConfirmationId = id;

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.ConfirmRefundResultAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Null((await AttemptAsync()).ConfirmationId);
    }

    [Fact]
    public async Task ConfirmRefundResult_OutstandingPartialReversal_PreservesReview()
    {
        var order = await PendingAsync(proof: true);
        await DeliverAsync(Event("refunded", null, "partial-refund", amount: CatalogSeeding.BasePrice - 1));
        var pending = await PendingRefundAsync(order);
        var request = Confirmation(order, pending.Attempt);

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.ConfirmRefundResultAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Null((await AttemptAsync()).ConfirmationId);
        Assert.Equal(RefundCheckStatus.Review, (await PendingRefundAsync(order)).CheckStatus);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task RequestRefundCheck_StaleVersion_ReturnsAbortedEvenAfterProviderCooldown()
    {
        var order = await PendingAsync();
        var reference = (await PendingRefundAsync(order)).Attempt;
        var request = new RequestRefundCheckRequest { Attempt = reference };
        await Operations.RequestRefundCheckAsync(request, Admin);
        Clock.Advance(TimeSpan.FromSeconds(2));

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.RequestRefundCheckAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.NotEqual(reference.UpdatedAt, (await PendingRefundAsync(order)).Attempt.UpdatedAt);
    }

    [Fact]
    public async Task ConfirmRefundResult_AlreadyResolvedAfterResponseLoss_RejectsReplay()
    {
        var order = await PendingAsync(proof: true);
        var pending = await PendingRefundAsync(order);
        var request = Confirmation(order, pending.Attempt);
        await Operations.ConfirmRefundResultAsync(request, Admin);

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.ConfirmRefundResultAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task ListRefundReviews_MalformedCursor_ReturnsInvalidArgument()
    {
        var request = new ListRefundReviewsRequest { Page = new PageRequest { Token = "bad" } };

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            Operations.ListRefundReviewsAsync(request, Viewer).ResponseAsync);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task ConfirmRefundResult_PendingEventAfterCrash_PreservesFirstConfirmation()
    {
        var id = await PendingAsync(proof: true);
        var originalActor = new AccountId(555);
        var originalTime = Clock.UtcNow;
        const string originalReason = "First operator approval";
        await using (var scope = Host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var ct = TestContext.Current.CancellationToken;
            var order = await db.Set<DomainOrder>()
                .Include(row => row.ManualRefundAttempts)
                .SingleAsync(ct);
            var paid = await db.Set<FakeRefund>().SingleAsync(ct);
            DomainReason.TryCreate(originalReason, out var reason);
            order.RecordRefundConfirmation(paid.Sequence, paid.EventId, originalActor, reason!, originalTime);
            order.AwaitRefundEvent(paid.Sequence, originalTime);
            var reversal = PaymentNotification.Reversed.Create(
                paid.EventId,
                paid.ProviderOrderId,
                paid.Amount,
                paid.CheckoutId,
                Billing.Domain.Orders.ReversalReason.Refund,
                paid.Sequence
            );
            db.Add(ProviderEventRow.From(EventId.New(), order.ProviderId, reversal, originalTime));
            await db.SaveChangesAsync(ct);
        }
        Clock.Advance(TimeSpan.FromSeconds(2));
        var pending = await PendingRefundAsync(id);

        await Operations.ConfirmRefundResultAsync(Confirmation(id, pending.Attempt), Admin);

        var attempt = await AttemptAsync();
        Assert.Equal(originalActor, attempt.ConfirmedBy);
        Assert.Equal(originalReason, attempt.ConfirmationReason!.Value);
        Assert.Equal(originalTime, attempt.ConfirmedAt);
        Assert.Equal(Billing.Domain.Orders.ManualRefundOutcome.Confirmed, attempt.Outcome);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    private async Task<OrderId> PendingAsync(int ageHours = 0, bool proof = false, bool review = false)
    {
        var order = await PaidOrderAsync();
        await RecordAttemptAsync(order, ageHours, proof, review);

        return order;
    }

    private async Task RecordAttemptAsync(OrderId id, int ageHours, bool proof, bool review)
    {
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var order = await db.Set<DomainOrder>().SingleAsync(item => item.Id == id, ct);
        var requested = Clock.UtcNow.AddHours(-ageHours);
        order.RequestRefund(requested);
        DomainReason.TryCreate(Original, out var reason);
        var sequence = order.RecordManualRefund(Operator, reason!, requested);
        if (review)
            order.ReviewRefund(DomainReview.AmountMismatch, requested);
        if (proof)
            db.Add(FakeRefund.Record(new ProviderRefundRequest(
                order.Id,
                sequence,
                order.CheckoutId,
                order.ProviderOrderId,
                order.Price
            )));
        await db.SaveChangesAsync(ct);
    }

    private async Task<Attempt> AttemptAsync()
    {
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var attempt = await db.Set<Attempt>().SingleAsync(TestContext.Current.CancellationToken);

        return attempt;
    }

    private async Task<RefundReview> PendingRefundAsync(OrderId order)
    {
        var response = await Operations.GetOrderAsync(new GetOrderRequest { OrderId = WireOrder(order) }, Viewer);

        return Assert.IsType<RefundReview>(response.PendingRefund);
    }

    private static ConfirmRefundResultRequest Confirmation(OrderId order, RefundAttemptRef attempt) =>
        new() { Attempt = attempt, ProviderConfirmationId = $"fake-refund-{order}-1", Reason = Explanation };

    private async Task<StatusCode> TryConfirmAsync(ConfirmRefundResultRequest request)
    {
        try
        {
            await Operations.ConfirmRefundResultAsync(request, Admin);

            return StatusCode.OK;
        }
        catch (RpcException error)
        {
            return error.StatusCode;
        }
    }
}
