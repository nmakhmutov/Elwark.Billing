using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class RowLockTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private static readonly SkuId Sku = new("sku");

    [Fact]
    public async Task ForUpdate_LockedRow_IsSkippedByAnotherTransaction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOfferAsync();
        await using var owner = Postgres.CreateScope();
        var ownerContext = owner.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var ownerTransaction = await ownerContext.Database.BeginTransactionAsync(cancellationToken);
        await ownerContext.Set<Offer>().ForUpdate().ToListAsync(cancellationToken);
        await using var other = Postgres.CreateScope();
        var context = other.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var claimed = await context.Set<Offer>().SkipLocked().ToListAsync(cancellationToken);

        Assert.Empty(claimed);
    }

    [Fact]
    public async Task ForShare_SharedRow_IsReadByAnotherShare()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOfferAsync();
        await using var owner = Postgres.CreateScope();
        var ownerContext = owner.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var ownerTransaction = await ownerContext.Database.BeginTransactionAsync(cancellationToken);
        await ownerContext.Set<Offer>().ForShare().ToListAsync(cancellationToken);
        await using var other = Postgres.CreateScope();
        var context = other.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var shared = await context.Set<Offer>().ForShare().ToListAsync(cancellationToken);

        Assert.Single(shared);
    }

    [Fact]
    public async Task ForUpdate_NoTransaction_Throws()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Set<Offer>().ForUpdate().ToListAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ForUpdate_JoinedQuery_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var query = context.Set<Offer>()
            .Join(context.Set<OfferPrice>(), offer => offer.Sku, price => price.Sku, (offer, price) => offer)
            .ForUpdate();

        await Assert.ThrowsAsync<InvalidOperationException>(() => query.ToListAsync(cancellationToken));
    }

    [Fact]
    public async Task ForUpdate_ExistsProjection_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Set<Offer>().ForUpdate().AnyAsync(cancellationToken));
    }

    [Fact]
    public async Task ForUpdate_CombinedWithForShare_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Set<Offer>().ForUpdate().ForShare().ToListAsync(cancellationToken));
    }

    [Fact]
    public async Task ForUpdate_BulkUpdate_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await Assert.ThrowsAsync<InvalidOperationException>(() => context.Set<Offer>()
            .ForUpdate()
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Active, true), cancellationToken));
    }

    [Fact]
    public async Task LockAdvisoryAsync_HeldKey_IsNotGrantedToAnotherTransaction()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var key = AdvisoryLockKey.ForCheckout(new ProductId("fit"), new AccountId(42), new IdempotencyKey("request"));
        await using var owner = Postgres.CreateScope();
        var ownerContext = owner.ServiceProvider.GetRequiredService<BillingDbContext>();
        await using var ownerTransaction = await ownerContext.Database.BeginTransactionAsync(cancellationToken);
        await ownerContext.Database.LockAdvisoryAsync(key, cancellationToken);
        await using var other = Postgres.CreateScope();
        var context = other.ServiceProvider.GetRequiredService<BillingDbContext>();

        var granted = await context.Database
            .SqlQuery<bool>($"""SELECT pg_try_advisory_xact_lock({key.Class}, {key.Object}) AS "Value" """)
            .SingleAsync(cancellationToken);

        Assert.False(granted);
    }

    private async Task SeedOfferAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.AddOffer(Sku);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
