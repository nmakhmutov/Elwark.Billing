using Billing.Application.Payments;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Common.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using DomainCheckoutId = Billing.Domain.CheckoutId;

namespace Billing.Integration.Tests.Api.Operations;

public abstract class ReviewEventsTest(PostgresFixture postgres) : OperationsTest(postgres)
{
    private protected const int LastFailures = 99;
    private protected static readonly TimeSpan HeldLimit = TimeSpan.FromDays(7);
    private protected static readonly TimeSpan Step = TimeSpan.FromSeconds(1);

    private protected async Task<ProviderEventRow> UnknownCheckoutAsync(string id = "paid-unknown")
    {
        Clock.Advance(Step);
        await DeliverAsync(Event("paid", new DomainCheckoutId(Guid.CreateVersion7()), id, $"order-{id}"));

        return await EventAsync(id);
    }

    private protected async Task<ProviderEventRow> SecondPaymentAsync()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));
        Clock.Advance(Step);
        await DeliverAsync(Event("paid", checkout, "paid-2", "order-2"));

        return await EventAsync("paid-2");
    }

    private protected async Task<ProviderEventRow> QuoteMismatchAsync()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Event("paid", checkout, "paid-1", amount: 1));

        return await EventAsync("paid-1");
    }

    private protected async Task<ProviderEventRow> UnreceivedReversalAsync(DomainCheckoutId? checkout = null)
    {
        await DeliverAsync(Refunded(checkout));
        Clock.Advance(HeldLimit);
        await ProcessAsync();

        return await EventAsync("refunded-1");
    }

    private protected async Task<ListReviewEventsResponse> ListAsync(ListReviewEventsRequest? request = null) =>
        await Operations.ListReviewEventsAsync(request ?? new ListReviewEventsRequest(), Viewer);

    private protected async Task RetryAsync(ProviderEventRow row) =>
        await Operations.RetryReviewEventAsync(Retry(row), Admin);

    private protected Task<RpcException> RefusalAsync(RetryReviewEventRequest request) =>
        Assert.ThrowsAsync<RpcException>(async () => await Operations.RetryReviewEventAsync(request, Admin));

    private protected static RetryReviewEventRequest Retry(ProviderEventRow row) =>
        new()
        {
            EventId = EventId.From(row.Id),
            UpdatedAt = Timestamp.FromDateTimeOffset(row.ProcessedAt!.Value)
        };
}
