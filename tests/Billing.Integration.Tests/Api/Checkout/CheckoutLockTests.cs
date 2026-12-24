using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using CheckoutStatus = Billing.Domain.Checkouts.CheckoutStatus;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using Offer = Billing.Domain.Offers.Offer;

namespace Billing.Integration.Tests.Api.Checkout;

public sealed class CheckoutLockTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private const string GatedSku = "folio.gated";
    private const long ChangedPrice = 9900;

    public override async ValueTask InitializeAsync()
    {
        await base.InitializeAsync();
        await Postgres.SeedProviderAsync(GatedProvider.Name, 1);
        await Postgres.SeedOfferAsync(GatedSku, TestProducts.Folio, GatedProvider.Name);
    }

    [Fact]
    public async Task CreateCheckout_ConcurrentFirstRequests_CreatesOneAttempt()
    {
        var key = AdvisoryLockKey.ForCheckout(
            new ProductId(TestProducts.Folio),
            new AccountId(Account),
            new IdempotencyKey(Key)
        );
        await using var blocker = await BlockingTransaction.StartAsync(
            Postgres,
            (context, token) => context.Database.LockAdvisoryAsync(key, token)
        );
        var first = CreateAsync();
        var second = CreateAsync();
        await Postgres.WaitUntilBlockedAsync(2);
        await blocker.CommitAsync();

        var sessions = await Task.WhenAll(first, second);

        Assert.Equal(sessions[0], sessions[1]);
        Assert.Single(await Postgres.ReadCheckoutsAsync());
    }

    [Fact]
    public async Task CreateCheckout_PriceChangedWhileReserving_QuotesTheCommittedPrice()
    {
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, ChangeBasePriceAsync);
        var pending = CreateAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        await blocker.CommitAsync();

        await pending;

        Assert.Equal(ChangedPrice, Assert.Single(await Postgres.ReadCheckoutsAsync()).Price.MinorUnits);
    }

    [Fact]
    public async Task CreateCheckout_ReservedAttemptWaitingThroughAPriceChange_KeepsTheQuotedPrice()
    {
        Gated.AnswerNext(new ProviderCheckoutResult.Uncertain());
        await Assert.ThrowsAsync<RpcException>(() => CreateGatedAsync());
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, async (context, token) =>
        {
            await LockCheckoutsAsync(context, token);
            await ChangeBasePriceAsync(context, token);
        });
        var pending = CreateGatedAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        await blocker.CommitAsync();

        await pending;

        Assert.Equal(
            [CatalogSeeding.BasePrice, CatalogSeeding.BasePrice],
            Gated.Requests.Select(request => request.Price.MinorUnits)
        );
    }

    [Fact]
    public async Task CreateCheckout_SessionExpiresWhileSavingTheUrl_DoesNotSaveIt()
    {
        Gated.Hold();
        var pending = CreateGatedAsync();
        await Gated.WaitForCallAsync();
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, LockCheckoutsAsync);
        Gated.Release();
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(DomainCheckout.Window);
        await blocker.CommitAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => pending);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Null(Assert.Single(await Postgres.ReadCheckoutsAsync()).Url);
    }

    [Fact]
    public async Task CreateCheckout_ProviderDisabledWhileSavingTheUrl_DoesNotSaveIt()
    {
        Gated.Hold();
        var pending = CreateGatedAsync();
        await Gated.WaitForCallAsync();
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, async (context, token) =>
        {
            var provider = await context.Set<PaymentProvider>()
                .SingleAsync(x => x.Id == GatedProvider.Name, token);
            provider.Disable(TestTime.Now);
            await context.SaveChangesAsync(token);
        });
        Gated.Release();
        await Postgres.WaitUntilBlockedAsync(1);
        await blocker.CommitAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => pending);

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
        Assert.Null(Assert.Single(await Postgres.ReadCheckoutsAsync()).Url);
    }

    [Fact]
    public async Task CreateCheckout_WindowEndsWhileWaitingForARoute_RollsBackTheNewAttempt()
    {
        Gated.AnswerNext(new ProviderCheckoutResult.Rejected());
        await Assert.ThrowsAsync<RpcException>(() => CreateGatedAsync());
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, LockGatedProviderAsync);
        var pending = CreateGatedAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(DomainCheckout.Window);
        await blocker.CommitAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => pending);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        var checkout = Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(CheckoutStatus.Failed, checkout.Status);
        Assert.Null(checkout.SupersededAt);
    }

    [Fact]
    public async Task CreateCheckout_SessionExpiresWhileWaitingForTheProvider_DoesNotReturnTheUrl()
    {
        await CreateGatedAsync();
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, LockGatedProviderAsync);
        var pending = CreateGatedAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(DomainCheckout.Window);
        await blocker.CommitAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => pending);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
    }

    [Fact]
    public async Task CreateCheckout_KeyInsertedByAnotherWriter_ReturnsAborted()
    {
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, async (context, token) =>
        {
            context.AddCheckout(Key, TestProducts.Folio);
            await context.SaveChangesAsync(token);
        });
        var pending = CreateAsync();
        await Postgres.WaitUntilBlockedAsync(1);
        await blocker.CommitAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() => pending);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.Single(await Postgres.ReadCheckoutsAsync());
    }

    [Fact]
    public async Task CreateCheckout_ConcurrentRetriesOfAnUncertainResult_StayWithTheSameAttempt()
    {
        await Postgres.SeedOfferAsync("folio.team", TestProducts.Folio, GatedProvider.Name, PaymentProvider.Fake);
        Gated.AnswerNext(new ProviderCheckoutResult.Uncertain());
        await Assert.ThrowsAsync<RpcException>(() => CreateAsync(CheckoutRequest(sku: "folio.team")));
        await using var blocker = await BlockingTransaction.StartAsync(Postgres, LockCheckoutsAsync);
        var first = CreateAsync(CheckoutRequest(sku: "folio.team"));
        var second = CreateAsync(CheckoutRequest(sku: "folio.team"));
        await Postgres.WaitUntilBlockedAsync(2);
        await blocker.CommitAsync();

        var sessions = await Task.WhenAll(first, second);

        Assert.Equal(sessions[0], sessions[1]);
        var checkout = Assert.Single(await Postgres.ReadCheckoutsAsync());
        Assert.Equal(GatedProvider.Name, checkout.ProviderId);
        Assert.Equal([checkout.Id], Gated.Calls.Distinct());
    }

    private Task<CreateCheckoutResponse> CreateGatedAsync() =>
        CreateAsync(CheckoutRequest(sku: GatedSku));

    private static Task LockCheckoutsAsync(BillingDbContext context, CancellationToken cancellationToken) =>
        context.Set<DomainCheckout>()
            .ForUpdate()
            .ToListAsync(cancellationToken);

    private static Task LockGatedProviderAsync(BillingDbContext context, CancellationToken cancellationToken) =>
        context.Set<PaymentProvider>()
            .ForUpdate()
            .Where(provider => provider.Id == GatedProvider.Name)
            .ToListAsync(cancellationToken);

    private static async Task ChangeBasePriceAsync(BillingDbContext context, CancellationToken cancellationToken)
    {
        var offers = await context.Set<Offer>()
            .Include(offer => offer.Prices)
            .ToListAsync(cancellationToken);
        var offer = offers.Single(x => x.Sku == new Domain.SkuId(CatalogSeeding.Sku));
        offer.ChangePrice(
            offer.PriceFor(null)!.Id,
            new Money(ChangedPrice, new Currency("EUR")),
            TestTime.Now.AddMinutes(1)
        );
        await context.SaveChangesAsync(cancellationToken);
    }
}
