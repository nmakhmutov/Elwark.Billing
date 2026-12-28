using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainOrderId = Billing.Domain.OrderId;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class RefundOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    [Fact]
    public async Task RefundOrder_BillingViewer_ReturnsPermissionDenied()
    {
        var order = await PaidOrderAsync();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(Request(order), Viewer));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task RefundOrder_UnknownOrder_ReturnsNotFound()
    {
        var order = DomainOrderId.New();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(Request(order), Admin));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task RefundOrder_PriceDeletedAfterPurchase_ReversesOrder()
    {
        var order = await PaidOrderAsync();
        var prices = await Operations.ListPricesAsync(new ListPricesRequest { ProviderItem = Item }, Admin);
        var price = Assert.Single(prices.Prices);
        await Operations.DeletePriceAsync(new DeletePriceRequest { PriceId = price.PriceId }, Admin);

        await Operations.RefundOrderAsync(Request(order), Admin);

        Assert.Equal(OrderStatus.Reversed, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
        var attempt = Assert.Single(await AttemptsAsync());
        Assert.Equal(1234, attempt.ActorId.Value);
        Assert.Equal("Manual refund approved", attempt.Reason.Value);
        Assert.Equal(ManualRefundOutcome.Confirmed, attempt.Outcome);
        Assert.Equal(Clock.UtcNow, attempt.RequestedAt);
        Assert.Equal(Clock.UtcNow, attempt.ResolvedAt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("contains@address")]
    [InlineData("line\u2028break")]
    public async Task RefundOrder_InvalidReason_ReturnsInvalidArgumentWithoutAttempt(string reason)
    {
        var order = await PaidOrderAsync();

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.RefundOrderAsync(new RefundOrderRequest { OrderId = WireOrder(order), Reason = reason }, Admin));

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
        Assert.Empty(await AttemptsAsync());
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task RefundOrder_ConcurrentRequests_PersistsOnlyOneAttempt()
    {
        var order = await PaidOrderAsync();

        var first = Operations.RefundOrderAsync(Request(order), Admin).ResponseAsync;
        var second = Operations.RefundOrderAsync(Request(order), Admin).ResponseAsync;
        var results = await Task.WhenAll(
            ObserveAsync(first),
            ObserveAsync(second));

        Assert.Equal(1, results.Count(result => result is null));
        Assert.Equal(StatusCode.FailedPrecondition, Assert.Single(results.OfType<StatusCode>()));
        Assert.Single(await AttemptsAsync());
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    private static async Task<StatusCode?> ObserveAsync(Task<Google.Protobuf.WellKnownTypes.Empty> call)
    {
        try
        {
            await call;
            return null;
        }
        catch (RpcException error)
        {
            return error.StatusCode;
        }
    }

    private async Task<IReadOnlyList<ManualRefundAttempt>> AttemptsAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var attempts = await context.Set<ManualRefundAttempt>()
            .AsNoTracking()
            .OrderBy(attempt => attempt.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);

        return attempts;
    }

    private static RefundOrderRequest Request(DomainOrderId order) =>
        new() { OrderId = WireOrder(order), Reason = "Manual refund approved" };
}
