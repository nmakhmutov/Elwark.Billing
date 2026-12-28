using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Integration.Tests.Payments;

public sealed class AccountSettlementBatchTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private SlowClosure _closure = null!;

    private protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        _closure = new SlowClosure(Clock);
        services.RemoveAll<ICheckoutClosure>();
        services.AddSingleton<ICheckoutClosure>(_closure);
    }

    [Fact]
    public async Task Clear_SlowUnresolvedHead_RotatesAndDetachesPaidOrderBeforeLeaseExpires()
    {
        var paidCheckout = await OpenAsync("paid");
        await DeliverAsync(Paid(paidCheckout));
        var unpaid = new List<CheckoutId>();
        for (var index = 0; index < 13; index++)
            unpaid.Add(await OpenAsync($"unpaid-{index}"));
        await using (var scope = Host.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            await sender.Send(new ReceiveAccountDeletedCommand(EventId.New(), new AccountId(Account), Clock.UtcNow),
                TestContext.Current.CancellationToken);
        }
        var started = Clock.UtcNow;

        await ClearAsync();

        Assert.Equal(8, _closure.Calls.Count);
        Assert.Equal(8, _closure.Calls.Distinct().Count());
        Assert.All(_closure.Calls, id => Assert.Contains(id, unpaid));
        Assert.Equal(TimeSpan.FromSeconds(76), Clock.UtcNow - started);
        Assert.Null(Assert.Single(await OrdersAsync()).AccountId);
        Assert.Equal(6, (await Postgres.ReadCheckoutsAsync()).Count);
        Assert.Equal(1, await JobsAsync());
        var blocked = _closure.Calls[0];
        var firstPass = _closure.Calls.ToHashSet();

        Clock.Advance(TimeSpan.FromMinutes(2) - (Clock.UtcNow - started));
        await ClearAsync();

        var secondPass = _closure.Calls.Skip(8).ToArray();
        Assert.Equal(6, secondPass.Length);
        Assert.Equal(5, secondPass.Count(id => !firstPass.Contains(id)));
        Assert.Equal(blocked, secondPass[^1]);
        Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(1, await JobsAsync());
        _closure.Resolve = true;
        Clock.Advance(TimeSpan.FromMinutes(2));
        await ClearAsync();

        Assert.Empty(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(0, await JobsAsync());
        Assert.Equal(15, _closure.Calls.Count);
    }

    private Task<ClearExpiredCheckoutUrlsResponse> ClearAsync() =>
        Host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

    private async Task<int> JobsAsync()
    {
        await using var scope = Host.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var count = await db.Set<AccountDeletionJob>().CountAsync(TestContext.Current.CancellationToken);

        return count;
    }

    private sealed class SlowClosure(FakeTimeProvider clock) : ICheckoutClosure
    {
        public ProviderId Id => Billing.Domain.PaymentProviders.PaymentProvider.Fake;
        public List<CheckoutId> Calls { get; } = [];
        public bool Resolve { get; set; }

        public Task<ProviderOrderId?> ConfirmClosedUnpaidAsync(CheckoutId id, CancellationToken cancellationToken)
        {
            Calls.Add(id);
            clock.Advance(TimeSpan.FromMilliseconds(9500));
            ProviderOrderId? result = !Resolve && id == Calls[0] ? null : new ProviderOrderId($"closed-{id}");

            return Task.FromResult(result);
        }
    }
}
