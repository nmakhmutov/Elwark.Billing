using Billing.Application;
using Billing.Application.Payments.RefundOrder;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billing.Integration.Tests.Payments;

public sealed class ManualRefundPersistenceTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private readonly GatedRefunds _refunds = new();

    [Fact]
    public async Task RefundOrder_ProviderRejects_PreservesRejectedAttempt()
    {
        var order = await PaidOrderAsync();
        var pending = RefundAsync(order, "Customer confirmed return");
        await _refunds.WaitForCallAsync();
        _refunds.Answer(ProviderRefundResult.Rejected.Create(new ProviderRefundObservation.Rejected(
            PaymentProvider.Fake, _refunds.Request!)));

        var result = await pending;

        Assert.IsType<Failure.RefundRejected>(result.Value);
        var attempt = Assert.Single(await AttemptsAsync());
        Assert.Equal(ManualRefundOutcome.Rejected, attempt.Outcome);
        Assert.Equal("Customer confirmed return", attempt.Reason.Value);
        Assert.Equal(1234, attempt.ActorId.Value);
        Assert.Equal(Clock.UtcNow, attempt.RequestedAt);
        Assert.Equal(Clock.UtcNow, attempt.ResolvedAt);
        Assert.Null(Assert.Single(await OrdersAsync()).RefundRequestedAt);
        Assert.Equal(1, _refunds.Calls);
    }

    [Fact]
    public async Task RefundOrder_AcceptedWithoutNotification_AdvancesRootVersionAfterProviderAnswer()
    {
        var order = await PaidOrderAsync();
        var pending = RefundAsync(order, "Customer confirmed return");
        await _refunds.WaitForCallAsync();
        var version = Assert.Single(await OrdersAsync()).Version;
        Assert.Equal(ManualRefundOutcome.Unknown, Assert.Single(await AttemptsAsync()).Outcome);

        _refunds.Answer(ProviderRefundResult.Accepted.Create(null));
        var result = await pending;

        Assert.Equal(Unit.Value, Assert.IsType<Success<Unit>>(result.Value).Value);
        Assert.NotEqual(version, Assert.Single(await OrdersAsync()).Version);
        Assert.Equal(ManualRefundOutcome.Accepted, Assert.Single(await AttemptsAsync()).Outcome);
        Assert.Equal(Clock.UtcNow, Assert.Single(await AttemptsAsync()).ResolvedAt);
    }

    [Fact]
    public async Task RefundOrder_TimeoutAndRetry_PreservesFirstUnknownReason()
    {
        var order = await PaidOrderAsync();
        var pending = RefundAsync(order, "First decision");
        await _refunds.WaitForCallAsync();
        var pendingAttempt = Assert.Single(await AttemptsAsync());
        Assert.Equal("First decision", pendingAttempt.Reason.Value);
        Assert.Equal(ManualRefundOutcome.Unknown, pendingAttempt.Outcome);

        Clock.Advance(TimeSpan.FromSeconds(10));
        var first = await pending;
        var version = Assert.Single(await OrdersAsync()).Version;
        Clock.Advance(TimeSpan.FromDays(1));
        _refunds.Answer(ProviderRefundResult.Accepted.Create(null));
        var second = await RefundAsync(order, "Second decision");
        var third = await RefundAsync(order, "Third decision");

        Assert.IsType<Failure.ProviderUnavailable>(first.Value);
        Assert.IsType<Failure.RefundPending>(second.Value);
        Assert.IsType<Failure.RefundPending>(third.Value);
        var attempt = Assert.Single(await AttemptsAsync());
        Assert.Equal("First decision", attempt.Reason.Value);
        Assert.Equal(ManualRefundOutcome.Unknown, attempt.Outcome);
        Assert.Null(attempt.ResolvedAt);
        Assert.Equal(version, Assert.Single(await OrdersAsync()).Version);
        Assert.Equal(1, _refunds.Calls);
    }

    [Fact]
    public async Task RefundOrder_PersistenceDenied_DoesNotCallProvider()
    {
        var order = await PaidOrderAsync();
        await Postgres.ArrangeAsync("REVOKE INSERT ON TABLE manual_refund_attempts FROM billing_runtime");
        try
        {
            await Assert.ThrowsAsync<DbUpdateException>(() => RefundAsync(order, "Customer confirmed return"));
        }
        finally
        {
            await Postgres.ArrangeAsync("GRANT INSERT ON TABLE manual_refund_attempts TO billing_runtime");
        }

        Assert.Equal(0, _refunds.Calls);
        Assert.Empty(await AttemptsAsync());
        Assert.Null(Assert.Single(await OrdersAsync()).RefundRequestedAt);
    }

    private protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.RemoveAll<IPaymentRefunds>();
        services.AddSingleton<IPaymentRefunds>(_refunds);
    }

    private async Task<OrderId> PaidOrderAsync()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        return Assert.Single(await OrdersAsync()).Id;
    }

    private async Task<Result<Unit>> RefundAsync(OrderId order, string reason)
    {
        await using var scope = Host.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var now = Clock.UtcNow;
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), now, now.AddMinutes(5), true, true, true);

        var result = await sender.Send(
            new RefundOrderCommand(order, reason, actor),
            TestContext.Current.CancellationToken);

        return result;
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

    private sealed class GatedRefunds : IPaymentRefunds
    {
        private readonly TaskCompletionSource<ProviderRefundResult> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource<bool> _called = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;

        public ProviderId Id => PaymentProvider.Fake;

        public ProviderRefundRequest? Request { get; private set; }

        public int Calls => Volatile.Read(ref _calls);

        public Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            Interlocked.Increment(ref _calls);
            _called.TrySetResult(true);

            return _answer.Task;
        }

        public void Answer(ProviderRefundResult result) => _answer.TrySetResult(result);

        public Task WaitForCallAsync() => _called.Task;
    }
}
