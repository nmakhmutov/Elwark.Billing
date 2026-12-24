using Billing.Application;
using Billing.Domain;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class UnitOfWorkTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string IdempotencyKey = "request";
    private static readonly SkuId Sku = new("sku");
    private static readonly SkuId OtherSku = new("other");

    [Fact]
    public async Task ExecuteAsync_AddedRow_Commits()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var outcome = await unitOfWork.ExecuteAsync(
            _ => Task.FromResult(context.AddOffer(Sku).Sku),
            cancellationToken
        );

        Assert.Equal(Sku, Assert.IsType<TransactionOutcome<SkuId>.Committed>(outcome).Value);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(1, await CountOffersAsync());
    }

    [Fact]
    public async Task TryExecuteAsync_Refusal_RollsBackSavedAndTrackedWrites()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var outcome = await unitOfWork.TryExecuteAsync<SkuId>(
            async token =>
            {
                context.AddOffer(Sku);
                await context.SaveChangesAsync(token);
                context.AddOffer(OtherSku);

                return TransactionStep<SkuId>.RollbackStep.Create(Sku);
            },
            cancellationToken
        );

        Assert.IsType<TransactionOutcome<SkuId>.Refused>(outcome);
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(0, await CountOffersAsync());
    }

    [Fact]
    public async Task ExecuteAsync_FailingOperation_RollsBackAndPropagates()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<TimeoutException>(() => unitOfWork.ExecuteAsync<SkuId>(
            async token =>
            {
                context.AddOffer(Sku);
                await context.SaveChangesAsync(token);

                throw new TimeoutException();
            },
            cancellationToken
        ));

        Assert.Empty(context.ChangeTracker.Entries());
        Assert.Equal(0, await CountOffersAsync());
    }

    [Fact]
    public async Task ExecuteAsync_RowChangedConcurrently_ReturnsConflicted()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOfferAsync();
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var outcome = await unitOfWork.ExecuteAsync(
            async token =>
            {
                var offer = await context.Set<OfferRow>().SingleAsync(token);
                await using var other = Postgres.CreateScope();
                await other.ServiceProvider.GetRequiredService<BillingDbContext>()
                    .Set<OfferRow>()
                    .ExecuteUpdateAsync(set => set.SetProperty(x => x.Active, true), token);
                context.Entry(offer).Property(x => x.ProductId).CurrentValue = new ProductId("folio");

                return offer.Sku;
            },
            cancellationToken
        );

        Assert.IsType<TransactionOutcome<SkuId>.Conflicted>(outcome);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ExecuteAsync_ChangedRow_AdvancesTheVersion()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var version = await SeedOfferAsync();
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await unitOfWork.ExecuteAsync(
            async token =>
            {
                var offer = await context.Set<OfferRow>().SingleAsync(token);
                context.Entry(offer).Property(x => x.Active).CurrentValue = true;

                return offer.Sku;
            },
            cancellationToken
        );

        var saved = await context.Set<OfferRow>().SingleAsync(cancellationToken);
        Assert.NotEqual(version, saved.Version);
    }

    [Fact]
    public async Task ExecuteAsync_RepeatedIdempotencyKey_ReturnsDuplicated()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var seed = Postgres.CreateScope();
        var seeded = seed.ServiceProvider.GetRequiredService<BillingDbContext>();
        seeded.AddCheckout(IdempotencyKey);
        await seeded.SaveChangesAsync(cancellationToken);
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var outcome = await unitOfWork.ExecuteAsync(
            _ => Task.FromResult(context.AddCheckout(IdempotencyKey).Id),
            cancellationToken
        );

        Assert.IsType<TransactionOutcome<CheckoutId>.Duplicated>(outcome);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ExecuteAsync_UnrecognizedUniqueViolation_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await SeedOfferAsync();
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<DbUpdateException>(() => unitOfWork.ExecuteAsync(
            _ => Task.FromResult(context.AddOffer(Sku).Sku),
            cancellationToken
        ));

        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task ExecuteAsync_NestedOperation_Throws()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        await Assert.ThrowsAsync<InvalidOperationException>(() => unitOfWork.ExecuteAsync(
            token => unitOfWork.ExecuteAsync(_ => Task.FromResult(Sku), token),
            cancellationToken
        ));
    }

    private async Task<uint> SeedOfferAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var offer = context.AddOffer(Sku);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return offer.Version;
    }

    private async Task<int> CountOffersAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var count = await context.Set<OfferRow>().CountAsync(TestContext.Current.CancellationToken);

        return count;
    }
}
