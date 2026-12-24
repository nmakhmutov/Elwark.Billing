using Billing.Application.Catalog.SetOffer;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Offers;
using Mediator;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Catalog;

public sealed class SetOfferCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly SkuId Sku = new("sku");
    private static readonly SkuId UnknownSku = new("unknown");
    private static readonly ProductId Product = new("folio");

    private readonly InMemoryStore _store = new();

    public SetOfferCommandHandlerTests() =>
        _store.Add(Offer.Create(Sku, Product, SkuAttributes.None, Now));

    [Fact]
    public async Task Handle_ExistingSkuWithoutUpdateTime_ReturnsOfferExists()
    {
        var command = new SetOfferCommand(Sku, Product, SkuAttributes.None, false, null);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.OfferExists>(result.Failure());
        Assert.True(_store.Offers.Single().Active);
    }

    [Fact]
    public async Task Handle_UnknownSkuWithUpdateTime_ReturnsSkuNotFound()
    {
        var command = new SetOfferCommand(UnknownSku, Product, SkuAttributes.None, true, Now);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.SkuNotFound>(result.Failure());
        Assert.Single(_store.Offers);
    }

    [Fact]
    public async Task Handle_StaleUpdateTime_ReturnsConcurrentUpdate()
    {
        var command = new SetOfferCommand(Sku, Product, SkuAttributes.None, false, Now.AddMinutes(-1));

        var result = await HandleAsync(command);

        Assert.IsType<Failure.ConcurrentUpdate>(result.Failure());
        Assert.True(_store.Offers.Single().Active);
    }

    [Fact]
    public async Task Handle_OtherProduct_ReturnsProductImmutable()
    {
        var command = new SetOfferCommand(Sku, new ProductId("fit"), SkuAttributes.None, true, Now);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.ProductImmutable>(result.Failure());
        Assert.Equal(Product, _store.Offers.Single().ProductId);
    }

    private async Task<Result<Unit>> HandleAsync(SetOfferCommand command)
    {
        var handler = new SetOfferCommandHandler(_store, new FakeUnitOfWork(), new FakeTimeProvider(Now));

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
