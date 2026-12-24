using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using CheckoutStatus = Elwark.Contracts.Billing.V1.CheckoutStatus;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;

namespace Billing.Integration.Tests.Api.Checkout;

public sealed class CheckoutCleanupTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ClearExpiredCheckoutUrls_CheckoutLockedByCreateCheckout_SkipsItWithoutWaiting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await CreateAsync();
        Clock.Advance(DomainCheckout.Window);
        await using var blocker = await BlockingTransaction.StartAsync(
            Postgres,
            (context, token) => context.Set<PaymentProvider>()
                .ForUpdate()
                .ToListAsync(token)
        );
        var pending = CreateAsync();
        await Postgres.WaitUntilBlockedAsync(1);

        var response = await CleanAsync().WaitAsync(Patience, cancellationToken);

        Assert.Equal(0, response.ClearedCount);
        await blocker.CommitAsync();
        await pending;
        var checkouts = await Postgres.ReadCheckoutsAsync();
        Assert.NotNull(checkouts[0].Url);
    }

    [Fact]
    public async Task CreateCheckout_CompletedKeyAfterCleanup_ReturnsCheckoutCompleted()
    {
        await CreateAsync();
        await Postgres.CompleteCheckoutsAsync();
        Clock.Advance(DomainCheckout.Window);
        await CleanAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync());

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("CHECKOUT_COMPLETED", detail.Code);
        Assert.Null(Assert.Single(await Postgres.ReadCheckoutsAsync()).Url);
    }

    [Fact]
    public async Task GetCheckout_ExpiredCheckoutAfterCleanup_ReturnsExpiredWithoutUrl()
    {
        var session = await CreateAsync();
        Clock.Advance(DomainCheckout.Window);
        await CleanAsync();

        var response = await ReadAsync(session.CheckoutId);

        Assert.Equal(CheckoutStatus.Expired, response.Status);
        Assert.False(response.HasUrl);
        Assert.Null(Assert.Single(await Postgres.ReadCheckoutsAsync()).Url);
    }

    [Fact]
    public async Task GetCheckout_CompletedCheckoutAfterCleanup_ReturnsCompletedWithoutUrl()
    {
        var session = await CreateAsync();
        await Postgres.CompleteCheckoutsAsync();
        Clock.Advance(DomainCheckout.Window);
        await CleanAsync();

        var response = await ReadAsync(session.CheckoutId);

        Assert.Equal(CheckoutStatus.Completed, response.Status);
        Assert.False(response.HasUrl);
        Assert.Null(Assert.Single(await Postgres.ReadCheckoutsAsync()).Url);
    }

    private Task<ClearExpiredCheckoutUrlsResponse> CleanAsync() =>
        Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());
}
