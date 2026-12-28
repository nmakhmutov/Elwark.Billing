using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainOffer = Billing.Domain.Offers.Offer;
using DomainPriceItem = Billing.Domain.Offers.OfferProviderItem;
using DomainProvider = Billing.Domain.PaymentProviders.PaymentProvider;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class PriceWriteOperationsTests(PostgresFixture postgres) : OperationsTest(postgres)
{
    private const string UnpricedSku = "folio.team.v1";
    private const long NewAmount = 5900;
    private static readonly Guid NewPriceId = new("01990000-0000-7000-8000-0000000000aa");

    [Fact]
    public async Task SetPrice_BillingAdmin_ChangesOfferPrice()
    {
        var price = await BasePriceAsync();
        price.AmountMinor = NewAmount;
        Clock.Advance(TimeSpan.FromMinutes(1));

        await SetAsync(price);

        var offers = await Host.ListOffersAsync(TestTokens.Product(), OffersRequest());
        Assert.Equal(NewAmount, Assert.Single(offers.Offers).AmountMinor);

        var catalog = await Operations.ListOffersAsync(new ListOffersRequest(), Admin);
        Assert.Equal(Clock.GetUtcNow(), Assert.Single(catalog.Offers).UpdatedAt.ToDateTimeOffset());
    }

    [Fact]
    public async Task SetPrice_BillingViewer_ReturnsPermissionDenied()
    {
        var price = await BasePriceAsync();
        price.AmountMinor = NewAmount;

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.SetPriceAsync(new SetPriceRequest { Price = price }, Viewer));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal(CatalogSeeding.BasePrice, (await BasePriceAsync()).AmountMinor);
    }

    [Fact]
    public async Task SetPrice_NewPriceId_AddsThePrice()
    {
        var price = NewPrice("FR");

        await SetAsync(price);

        var stored = await PriceAsync(NewPriceId);
        Assert.Equal("FR", stored.Country);
        Assert.Equal(NewAmount, stored.AmountMinor);
        Assert.Equal(Fake, Assert.Single(stored.Bindings).ProviderId.Value);
    }

    [Fact]
    public async Task SetPrice_ExistingPriceWithoutUpdatedAt_ReturnsAlreadyExists()
    {
        var price = await BasePriceAsync();
        price.UpdatedAt = null;

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.AlreadyExists, error.StatusCode);
        Assert.Equal("PRICE_EXISTS", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetPrice_UnknownPriceWithUpdatedAt_ReturnsNotFound()
    {
        var price = NewPrice("FR");
        price.UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now);

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task SetPrice_StaleUpdatedAt_ReturnsAborted()
    {
        var price = await BasePriceAsync();
        price.UpdatedAt = Timestamp.FromDateTimeOffset(TestTime.Now.AddMinutes(-1));
        price.AmountMinor = NewAmount;

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        Assert.Equal(CatalogSeeding.BasePrice, (await BasePriceAsync()).AmountMinor);
    }

    [Fact]
    public async Task SetPrice_UnknownSku_ReturnsNotFound()
    {
        var price = NewPrice("FR");
        price.Sku = WireSku(UnpricedSku);

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
    }

    [Fact]
    public async Task SetPrice_OtherSkuForExistingPrice_ReturnsFailedPrecondition()
    {
        await Postgres.SeedOfferAsync(UnpricedSku, TestProducts.Folio);
        var price = await BasePriceAsync();
        price.Sku = WireSku(UnpricedSku);

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("SKU_IMMUTABLE", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetPrice_SecondActiveBasePrice_ReturnsFailedPrecondition()
    {
        var price = NewPrice(null);

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("ACTIVE_PRICE_EXISTS", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetPrice_UnknownProvider_ReturnsFailedPrecondition()
    {
        var price = NewPrice("FR");
        price.Bindings[0].ProviderId = WireProvider("stripe");

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("UNKNOWN_PROVIDER", DetailOf(error).Code);
    }

    [Fact]
    public async Task SetPrice_DuplicateProviderBindings_ReportsTheBindingsField()
    {
        var price = NewPrice("FR");
        price.Bindings.Add(price.Bindings[0].Clone());

        var error = await RejectedAsync(price);

        Assert.Equal("bindings", Assert.Single(DetailOf(error).Violations).Field);
    }

    [Fact]
    public async Task SetPrice_NegativeBindingPriority_ReturnsInvalidArgument()
    {
        var price = NewPrice("FR");
        price.Bindings[0].Priority = -1;

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Theory]
    [InlineData(0, "EUR", "FR", "item")]
    [InlineData(100, "eur", "FR", "item")]
    [InlineData(100, "EUR", "France", "item")]
    [InlineData(100, "EUR", "FR", "")]
    public async Task SetPrice_InvalidValue_ReturnsInvalidArgument(
        long amount,
        string currency,
        string country,
        string item
    )
    {
        var price = NewPrice(country);
        price.AmountMinor = amount;
        price.Currency = currency;
        price.Bindings[0].ProviderItem = item;

        var error = await RejectedAsync(price);

        Assert.Equal(StatusCode.InvalidArgument, error.StatusCode);
    }

    [Fact]
    public async Task SetPrice_OtherBindingSet_AddsChangesAndRemovesBindings()
    {
        await Postgres.SeedProviderAsync(new Billing.Domain.ProviderId("stripe"), 1);
        var price = await BasePriceAsync();
        price.Bindings[0].ProviderItem = "changed";
        price.Bindings[0].Active = false;
        price.Bindings.Add(Binding("stripe", "added", 2));
        Clock.Advance(TimeSpan.FromMinutes(1));
        await SetAsync(price);
        var replaced = await BasePriceAsync();
        replaced.Bindings.RemoveAt(0);
        Clock.Advance(TimeSpan.FromMinutes(1));

        await SetAsync(replaced);

        var stored = await BasePriceAsync();
        Assert.Equal([Binding("stripe", "added", 2)], stored.Bindings);
    }

    [Fact]
    public async Task SetPrice_InactiveThenActive_ReactivatesThePrice()
    {
        var price = await BasePriceAsync();
        price.Active = false;
        Clock.Advance(TimeSpan.FromMinutes(1));
        await SetAsync(price);
        var inactive = await BasePriceAsync();
        inactive.Active = true;
        Clock.Advance(TimeSpan.FromMinutes(1));

        await SetAsync(inactive);

        Assert.True((await BasePriceAsync()).Active);
    }

    [Fact]
    public async Task SetPrice_ExistingCheckoutAndOrder_StayUnchanged()
    {
        var order = await PaidOrderAsync();
        var checkout = await SnapshotAsync();
        var stored = await StoredOrderAsync(order);
        var price = await BasePriceAsync();
        price.AmountMinor = NewAmount;
        price.Bindings[0].ProviderItem = "changed";
        Clock.Advance(TimeSpan.FromMinutes(1));

        await SetAsync(price);

        Assert.Equal(checkout, await SnapshotAsync());
        Assert.Equal(stored, await StoredOrderAsync(order));
    }

    [Fact]
    public async Task SetPrice_PendingCheckoutPaidAfterwards_CreatesOrderFromSnapshot()
    {
        var checkout = await OpenAsync();
        var price = await BasePriceAsync();
        var original = price.PriceId;
        price.AmountMinor = NewAmount;
        price.Bindings[0].ProviderItem = "changed";
        Clock.Advance(TimeSpan.FromMinutes(1));
        await SetAsync(price);

        await DeliverAsync(Paid(checkout));

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(CatalogSeeding.BasePrice, order.Price.MinorUnits);
        Assert.Equal(original, WirePrice(order.PriceId));
        Assert.Equal(Item, order.ProviderItem.ToString());
    }

    [Fact]
    public async Task SetPrice_ConcurrentUpdatesWithSameClock_AbortsTheLoser()
    {
        var price = await BasePriceAsync();
        price.AmountMinor = NewAmount;
        await using var blocker = await HoldOfferAsync();
        var first = OutcomeAsync(price);
        var second = OutcomeAsync(price);
        await Postgres.WaitUntilBlockedAsync(2);
        await blocker.CommitAsync();

        var outcomes = await Task.WhenAll(first, second);

        Assert.Equal([StatusCode.OK, StatusCode.Aborted], outcomes.Order());
    }

    [Fact]
    public async Task SetPrice_BindingChangeWithSameClock_AbortsStaleOfferUpdate()
    {
        var catalog = await Operations.ListOffersAsync(new ListOffersRequest(), Admin);
        var offer = Assert.Single(catalog.Offers);
        var price = await BasePriceAsync();
        price.Bindings[0].ProviderItem = "changed";
        await SetAsync(price);
        offer.Active = false;
        var request = new SetOfferRequest { Offer = offer };

        var error = await Assert.ThrowsAsync<RpcException>(() => Operations.SetOfferAsync(request, Admin).ResponseAsync);

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
    }

    [Fact]
    public async Task SetPrice_ConfirmationExpiresWaitingForProviderLock_ReturnsPermissionDenied()
    {
        var price = await BasePriceAsync();
        price.AmountMinor = NewAmount;
        await using var blocker = await BlockingTransaction.StartAsync(
            Postgres,
            (context, token) => context.Set<DomainProvider>()
                .ForUpdate()
                .Where(provider => provider.Id == DomainProvider.Fake)
                .Select(provider => provider.Id)
                .ToListAsync(token)
        );
        var rejected = RejectedAsync(price);
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(TimeSpan.FromSeconds(121));
        await blocker.CommitAsync();

        var error = await rejected;

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal("WRITE_OPERATOR_DENIED", DetailOf(error).Code);
        Assert.Equal(CatalogSeeding.BasePrice, (await BasePriceAsync()).AmountMinor);
    }

    [Fact]
    public async Task SetPrice_ConcurrentCreations_ReturnsAlreadyExistsToTheLoser()
    {
        var price = NewPrice("FR");
        await using var blocker = await HoldOfferAsync();
        var first = OutcomeAsync(price);
        var second = OutcomeAsync(price);
        await Postgres.WaitUntilBlockedAsync(2);
        await blocker.CommitAsync();

        var outcomes = await Task.WhenAll(first, second);

        Assert.Equal([StatusCode.OK, StatusCode.AlreadyExists], outcomes.Order());
    }

    [Fact]
    public async Task SetPrice_PriceIdTakenMeanwhileByAnotherSku_ReturnsSkuImmutable()
    {
        await Postgres.SeedOfferAsync(UnpricedSku, TestProducts.Folio);
        await using var blocker = await InsertUncommittedPriceAsync(UnpricedSku);
        var rejected = RejectedAsync(NewPrice("FR"));
        await Postgres.WaitUntilBlockedAsync(1);
        await blocker.CommitAsync();

        var error = await rejected;

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
        Assert.Equal("SKU_IMMUTABLE", DetailOf(error).Code);
    }

    [Fact]
    public async Task DeletePrice_ExistingPrice_RemovesThePriceAndItsBindings()
    {
        var price = await BasePriceAsync();

        await Operations.DeletePriceAsync(new DeletePriceRequest { PriceId = price.PriceId }, Admin);

        var response = await Operations.ListPricesAsync(new ListPricesRequest(), Admin);
        Assert.Equal(CatalogSeeding.PricedCountry, Assert.Single(response.Prices).Country);
        Assert.Equal(1, await BindingCountAsync());
    }

    [Fact]
    public async Task DeletePrice_ExistingCheckoutAndOrder_StayUnchanged()
    {
        var order = await PaidOrderAsync();
        var checkout = await SnapshotAsync();
        var stored = await StoredOrderAsync(order);
        var price = await BasePriceAsync();

        await Operations.DeletePriceAsync(new DeletePriceRequest { PriceId = price.PriceId }, Admin);

        Assert.Equal(checkout, await SnapshotAsync());
        Assert.Equal(stored, await StoredOrderAsync(order));
    }

    [Fact]
    public async Task DeletePrice_TokenExpiresWaitingForOfferLock_ReturnsPermissionDenied()
    {
        var now = TimeProvider.System.UtcNow;
        Clock.SetUtcNow(now);
        var token = TestTokens.Staff(verifiedAt: now);
        token.Expires = now.AddMinutes(1).UtcDateTime;
        var price = await BasePriceAsync();
        await using var blocker = await HoldOfferAsync();
        var request = new DeletePriceRequest { PriceId = price.PriceId };
        var rejected = Assert.ThrowsAsync<RpcException>(() =>
            Operations.DeletePriceAsync(request, Host.Call(token)).ResponseAsync);
        await Postgres.WaitUntilBlockedAsync(1);
        Clock.Advance(TimeSpan.FromMinutes(1));
        await blocker.CommitAsync();

        var error = await rejected;

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal("WRITE_OPERATOR_DENIED", DetailOf(error).Code);
        Assert.Equal(price, await BasePriceAsync());
    }

    [Fact]
    public async Task DeletePrice_PendingCheckoutPaidAfterwards_CreatesOrderFromSnapshot()
    {
        var checkout = await OpenAsync();
        var price = await BasePriceAsync();
        await Operations.DeletePriceAsync(new DeletePriceRequest { PriceId = price.PriceId }, Admin);

        await DeliverAsync(Paid(checkout));

        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Equal(CatalogSeeding.BasePrice, order.Price.MinorUnits);
        Assert.Equal(price.PriceId, WirePrice(order.PriceId));
        Assert.Equal(Item, order.ProviderItem.ToString());
    }

    [Fact]
    public async Task DeletePrice_UnknownPrice_ReturnsNotFound()
    {
        var request = new DeletePriceRequest { PriceId = WirePrice(NewPriceId) };

        var error = await Assert.ThrowsAsync<RpcException>(async () =>
            await Operations.DeletePriceAsync(request, Admin));

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        Assert.Equal("PRICE_NOT_FOUND", DetailOf(error).Code);
    }

    private static ProviderBinding Binding(string provider, string item, int priority) =>
        new()
        {
            ProviderId = WireProvider(provider),
            ProviderItem = item,
            Active = true,
            Priority = priority
        };

    private static OfferPrice NewPrice(string? country)
    {
        var price = new OfferPrice
        {
            PriceId = WirePrice(NewPriceId),
            Sku = WireSku(),
            AmountMinor = NewAmount,
            Currency = "EUR",
            Active = true,
            Bindings = { Binding(Fake, "new-item", 1) }
        };
        if (country is not null)
            price.Country = country;

        return price;
    }

    private async Task SetAsync(OfferPrice price) =>
        await Operations.SetPriceAsync(new SetPriceRequest { Price = price }, Admin);

    private Task<RpcException> RejectedAsync(OfferPrice price) =>
        Assert.ThrowsAsync<RpcException>(() => SetAsync(price));

    private async Task<StatusCode> OutcomeAsync(OfferPrice price)
    {
        try
        {
            await SetAsync(price);

            return StatusCode.OK;
        }
        catch (RpcException exception)
        {
            return exception.StatusCode;
        }
    }

    private async Task<OfferPrice> BasePriceAsync()
    {
        var response = await Operations.ListPricesAsync(new ListPricesRequest { Sku = WireSku() }, Admin);

        return response.Prices.Single(price => !price.HasCountry);
    }

    private async Task<OfferPrice> PriceAsync(Guid id)
    {
        var response = await Operations.ListPricesAsync(new ListPricesRequest(), Admin);

        return response.Prices.Single(price => price.PriceId.Equals(WirePrice(id)));
    }

    private Task<BlockingTransaction> HoldOfferAsync() =>
        BlockingTransaction.StartAsync(
            Postgres,
            async (context, token) => await context.Set<DomainOffer>()
                .ForUpdate()
                .Where(offer => offer.Sku == new SkuId(Sku))
                .Select(offer => offer.Sku)
                .ToListAsync(token)
        );

    private Task<BlockingTransaction> InsertUncommittedPriceAsync(string sku) =>
        BlockingTransaction.StartAsync(
            Postgres,
            async (context, token) =>
            {
                var offer = await context.Set<DomainOffer>()
                    .Include(existing => existing.Prices)
                    .SingleAsync(existing => existing.Sku == new SkuId(sku), token);
                var price = new Money(NewAmount, new Currency("EUR"));
                var id = new Billing.Domain.PriceId(NewPriceId);
                offer.SetPrice(id, price, new Country("IT"), true, [], TestTime.Now);
                await context.SaveChangesAsync(token);
            }
        );

    private async Task<int> BindingCountAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var count = await context.Set<DomainPriceItem>()
            .CountAsync(TestContext.Current.CancellationToken);

        return count;
    }

    private async Task<(Money, Billing.Domain.PriceId, ProviderItem, DateTimeOffset)> SnapshotAsync()
    {
        var checkouts = await Postgres.ReadCheckoutsAsync();
        var checkout = checkouts.Single();

        return (checkout.Price, checkout.PriceId, checkout.ProviderItem, checkout.UpdatedAt);
    }

    private async Task<(long Amount, Billing.Domain.PriceId PriceId, ProviderItem Item)> StoredOrderAsync(OrderId id)
    {
        var orders = await OrdersAsync();
        var order = orders.Single(item => item.Id == id);

        return (order.Price.MinorUnits, order.PriceId, order.ProviderItem);
    }
}
