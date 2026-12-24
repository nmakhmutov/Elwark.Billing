using Billing.Application;
using Billing.Application.Payments;
using Billing.Application.Payments.ListReviewEvents;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainCheckoutId = Billing.Domain.CheckoutId;
using WireCheckoutId = Elwark.Contracts.Billing.V1.CheckoutId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class ReviewEventListTests(PostgresFixture postgres) : ReviewEventsTest(postgres)
{
    private const int UnknownReason = 99;
    private const string StoreUnknownKind =
        "ALTER TABLE provider_events DROP CONSTRAINT ck_provider_events_kind; "
        + "UPDATE provider_events SET kind = 9";

    [Fact]
    public async Task ListReviewEvents_EventWithoutAnOrder_ReturnsItsStoredValues()
    {
        var checkout = new DomainCheckoutId(Guid.CreateVersion7());
        await DeliverAsync(Event("paid", checkout, "paid-unknown"));
        var row = await EventAsync("paid-unknown");

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.Equal(EventId.From(row.Id), item.EventId);
        Assert.Equal(Fake, item.ProviderId.Value);
        Assert.Equal(PaymentEventKind.Paid, item.Kind);
        Assert.Equal(PaymentReviewReason.UnknownCheckout, item.Reason);
        Assert.Equal(ProviderOrder, item.ProviderOrderId);
        Assert.Equal(WireCheckoutId.From(checkout), item.CheckoutId);
        Assert.Null(item.OrderId);
        Assert.Equal(CatalogSeeding.BasePrice, item.AmountMinor);
        Assert.Equal("EUR", item.Currency);
        Assert.Equal(Timestamp.FromDateTimeOffset(row.ReceivedAt), item.ReceivedAt);
        Assert.Equal(Timestamp.FromDateTimeOffset(row.ProcessedAt!.Value), item.UpdatedAt);
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListReviewEvents_EventOfAnExistingOrder_ReturnsTheOrderId()
    {
        var other = await OpenAsync("request-other");
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        await DeliverAsync(Refunded(other));
        var order = Assert.Single(await OrdersAsync()).Id;

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.Equal(WireOrder(order), item.OrderId);
        Assert.Equal(PaymentEventKind.Refunded, item.Kind);
        Assert.Equal(PaymentReviewReason.ProviderOrderConflict, item.Reason);
    }

    [Fact]
    public async Task ListReviewEvents_SeveralEvents_ReturnsOnlyReviewNewestFirst()
    {
        var first = await UnknownCheckoutAsync("paid-a");
        Clock.Advance(Step);
        await DeliverAsync(Refunded(null));
        var second = await UnknownCheckoutAsync("paid-b");

        var response = await ListAsync();

        Assert.Equal(
            [EventId.From(second.Id), EventId.From(first.Id)],
            response.Events.Select(item => item.EventId)
        );
    }

    [Fact]
    public async Task ListReviewEvents_MoreThanTheLimit_ReturnsTheTokenOfTheLastReturnedEvent()
    {
        await UnknownCheckoutAsync("paid-a");
        var last = await UnknownCheckoutAsync("paid-b");
        await UnknownCheckoutAsync("paid-c");

        var response = await ListAsync(Page(2));

        Assert.Equal(PageRequest.NextTokenAfter(last.Id.Value), response.NextToken);
    }

    [Fact]
    public async Task ListReviewEvents_NextPage_ReturnsTheFollowingEvents()
    {
        var oldest = await UnknownCheckoutAsync("paid-a");
        var last = await UnknownCheckoutAsync("paid-b");
        await UnknownCheckoutAsync("paid-c");

        var response = await ListAsync(Page(2, PageRequest.NextTokenAfter(last.Id.Value)));

        Assert.Equal(EventId.From(oldest.Id), Assert.Single(response.Events).EventId);
        Assert.False(response.HasNextToken);
    }

    [Fact]
    public async Task ListReviewEvents_ReasonFilter_ReturnsOnlyThatReason()
    {
        var mismatch = await QuoteMismatchAsync();
        await UnknownCheckoutAsync();
        var request = new ListReviewEventsRequest { Reason = PaymentReviewReason.QuoteMismatch };

        var response = await ListAsync(request);

        Assert.Equal(EventId.From(mismatch.Id), Assert.Single(response.Events).EventId);
    }

    [Theory]
    [InlineData(PaymentReviewReason.Unspecified)]
    [InlineData((PaymentReviewReason)UnknownReason)]
    public async Task ListReviewEvents_ReasonOutsideTheContract_ReturnsInvalidArgument(PaymentReviewReason reason)
    {
        var request = new ListReviewEventsRequest { Reason = reason };

        var error = await Assert.ThrowsAsync<RpcException>(() => ListAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("reason", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Fact]
    public async Task ListReviewEvents_UnreadableToken_ReturnsInvalidArgument()
    {
        var request = Page(2, "not-a-token");

        var error = await Assert.ThrowsAsync<RpcException>(() => ListAsync(request));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Equal("page.token", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Theory]
    [InlineData("currency = 'x'")]
    [InlineData("currency = ''")]
    public async Task ListReviewEvents_UnreadableCurrency_LeavesItAbsent(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.False(item.HasCurrency);
        Assert.Equal(CatalogSeeding.BasePrice, item.AmountMinor);
    }

    [Theory]
    [InlineData("amount_minor = 0")]
    [InlineData("amount_minor = -5")]
    public async Task ListReviewEvents_UnreadableAmount_LeavesItAbsent(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.False(item.HasAmountMinor);
        Assert.Equal("EUR", item.Currency);
    }

    [Theory]
    [InlineData("provider_order_id = ''")]
    [InlineData("provider_order_id = E'order\\n1'")]
    [InlineData("provider_order_id = repeat('a', 300)")]
    public async Task ListReviewEvents_UnreadableProviderOrderId_LeavesItAbsent(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        Assert.False(Assert.Single(response.Events).HasProviderOrderId);
    }

    [Fact]
    public async Task ListReviewEvents_UnreadableProviderId_LeavesItAbsent()
    {
        await CorruptedAsync("provider_id = '  '");

        var response = await ListAsync();

        Assert.Null(Assert.Single(response.Events).ProviderId);
    }

    [Fact]
    public async Task ListReviewEvents_EmptyCheckoutId_LeavesItAbsent()
    {
        await CorruptedAsync("checkout_id = '00000000-0000-0000-0000-000000000000'");

        var response = await ListAsync();

        Assert.Null(Assert.Single(response.Events).CheckoutId);
    }

    [Theory]
    [InlineData("review_reason = 99")]
    [InlineData("review_reason = NULL")]
    public async Task ListReviewEvents_UnknownStoredReason_ReturnsUnspecified(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        Assert.Equal(PaymentReviewReason.Unspecified, Assert.Single(response.Events).Reason);
    }

    [Fact]
    public async Task ListReviewEvents_MissingSetAsideTime_LeavesUpdatedAtAbsent()
    {
        await CorruptedAsync("processed_at = NULL");

        var response = await ListAsync();

        Assert.Null(Assert.Single(response.Events).UpdatedAt);
    }

    [Fact]
    public async Task ListReviewEvents_UnknownStoredKind_ReturnsUnspecified()
    {
        await UnknownCheckoutAsync();
        await using var scope = Host.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        await using var transaction = await context.Database.BeginTransactionAsync(
            TestContext.Current.CancellationToken
        );
        await context.Database.ExecuteSqlRawAsync(StoreUnknownKind, TestContext.Current.CancellationToken);

        var result = await sender.Send(
            new ListReviewEventsQuery(null, null, PageWindow.DefaultLimit),
            TestContext.Current.CancellationToken
        );

        var page = result.Match(value => value, failure => throw new InvalidOperationException(failure.Code));
        Assert.Equal(PaymentEventKind.Unspecified, ReviewEvent.From(Assert.Single(page.Items)).Kind);
    }

    [Theory]
    [InlineData("processed_at = '20000-01-01'")]
    [InlineData("processed_at = '0044-03-15 BC'")]
    [InlineData("processed_at = 'infinity'")]
    [InlineData("processed_at = '-infinity'")]
    public async Task ListReviewEvents_SetAsideTimeOutsideTheRange_LeavesUpdatedAtAbsent(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.Null(item.UpdatedAt);
        Assert.NotNull(item.ReceivedAt);
    }

    [Theory]
    [InlineData("received_at = '20000-01-01'")]
    [InlineData("received_at = '0044-03-15 BC'")]
    [InlineData("received_at = 'infinity'")]
    [InlineData("received_at = '-infinity'")]
    public async Task ListReviewEvents_ReceivedTimeOutsideTheRange_LeavesReceivedAtAbsent(string assignment)
    {
        await CorruptedAsync(assignment);

        var response = await ListAsync();

        var item = Assert.Single(response.Events);
        Assert.Null(item.ReceivedAt);
        Assert.NotNull(item.UpdatedAt);
    }

    [Fact]
    public async Task ListReviewEvents_EmptyEventId_LeavesItAbsent()
    {
        await CorruptedAsync("id = '00000000-0000-0000-0000-000000000000'");

        var response = await ListAsync();

        Assert.Null(Assert.Single(response.Events).EventId);
    }

    [Fact]
    public async Task ListReviewEvents_UnreadableRowAmongReadableOnes_ReturnsAll()
    {
        await UnknownCheckoutAsync("paid-a");
        await UnknownCheckoutAsync("paid-b");
        await ExecuteAsync(
            "UPDATE provider_events SET currency = 'x', provider_id = '', provider_order_id = '', "
            + $"amount_minor = 0, review_reason = {(int)ReviewReason.Unreadable} "
            + "WHERE provider_event_id = 'paid-a'"
        );

        var response = await ListAsync();

        Assert.Equal(
            [PaymentReviewReason.UnknownCheckout, PaymentReviewReason.Unreadable],
            response.Events.Select(item => item.Reason)
        );
    }

    private static ListReviewEventsRequest Page(int limit, string? token = null)
    {
        var page = new PageRequest { Limit = limit };
        if (token is not null)
            page.Token = token;

        return new ListReviewEventsRequest { Page = page };
    }

    private async Task CorruptedAsync(string assignment)
    {
        await UnknownCheckoutAsync();
        await ExecuteAsync($"UPDATE provider_events SET {assignment}");
    }
}
