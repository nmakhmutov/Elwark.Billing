using Billing.Application;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class ExpiredCheckoutUrlTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const int MoreThanOneBatch = 1_201;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task ClearExpired_MoreRowsThanOneBatch_ClearsThemAll()
    {
        await Postgres.SeedCheckoutsAsync("expired", MoreThanOneBatch, CheckoutSeeding.Expired);

        var cleared = await ClearAsync();

        Assert.Equal(MoreThanOneBatch, cleared);
        Assert.All(await Postgres.CheckoutsAsync(), checkout => Assert.Null(checkout.Url));
    }

    [Fact]
    public async Task ClearExpired_ExpiredRow_KeepsItsKeyStatusAndCreationFacts()
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        var before = Assert.Single(await Postgres.CheckoutsAsync());

        await ClearAsync();

        var after = Assert.Single(await Postgres.CheckoutsAsync());
        Assert.Equal(
            (before.Id, before.IdempotencyKey, before.Status, before.CreatedAt, before.ExpiresAt, before.SupersededAt),
            (after.Id, after.IdempotencyKey, after.Status, after.CreatedAt, after.ExpiresAt, after.SupersededAt)
        );
        Assert.NotEqual(before.Version, after.Version);
    }

    [Theory]
    [InlineData(CheckoutStatus.Pending)]
    [InlineData(CheckoutStatus.Completed)]
    [InlineData(CheckoutStatus.Expired)]
    [InlineData(CheckoutStatus.Failed)]
    public async Task ClearExpired_ExpiredRowInAnyStatus_ClearsTheUrlAndKeepsTheStatus(CheckoutStatus status)
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await SetStatusAsync(status);

        await ClearAsync();

        var checkout = Assert.Single(await Postgres.CheckoutsAsync());
        Assert.Null(checkout.Url);
        Assert.Equal(status, checkout.Status);
    }

    [Fact]
    public async Task ClearExpired_ReplayedIdempotencyKey_StillConflicts()
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await ClearAsync();
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.AddCheckout("expired-0");

        await Assert.ThrowsAsync<DbUpdateException>(() =>
            context.SaveChangesAsync(TestContext.Current.CancellationToken)
        );
    }

    [Fact]
    public async Task ClearExpired_LockedRow_IsSkippedWithoutWaiting()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Postgres.SeedCheckoutsAsync("expired", 3, CheckoutSeeding.Expired);
        await using var owner = Postgres.CreateScope();
        var context = owner.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var locked = new IdempotencyKey("expired-1");
        await context.Set<Checkout>()
            .Where(checkout => checkout.IdempotencyKey == locked)
            .ForUpdate()
            .ToListAsync(cancellationToken);

        var cleared = await ClearAsync().WaitAsync(Patience, cancellationToken);

        Assert.Equal(2, cleared);
        Assert.Equal(
            [null, CheckoutSeeding.Url, null],
            (await Postgres.CheckoutsAsync())
                .Select(checkout => checkout.Url?.Value)
        );
    }

    [Fact]
    public async Task ClearExpired_TwoParallelRuns_ClearEveryRowExactlyOnce()
    {
        await Postgres.SeedCheckoutsAsync("expired", MoreThanOneBatch, CheckoutSeeding.Expired);

        var runs = await Task.WhenAll(ClearAsync(), ClearAsync())
            .WaitAsync(Patience, TestContext.Current.CancellationToken);

        Assert.Equal(MoreThanOneBatch, runs.Sum());
        Assert.All(await Postgres.CheckoutsAsync(), checkout => Assert.Null(checkout.Url));
    }

    private async Task SetStatusAsync(CheckoutStatus status)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Set<Checkout>()
            .ExecuteUpdateAsync(
                set => set.SetProperty(checkout => checkout.Status, status),
                TestContext.Current.CancellationToken
            );
    }

    private async Task<long> ClearAsync()
    {
        await using var scope = Postgres.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();

        var result = await sender.Send(new ClearExpiredCheckoutUrlsCommand(), TestContext.Current.CancellationToken);

        return result.Match(cleared => cleared, failure => throw new InvalidOperationException(failure.Code));
    }
}
