using Billing.Application.Catalog.SetPrice;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Offers;
using Mediator;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Catalog;

public sealed class SetPriceCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly SkuId Sku = new("sku");
    private static readonly PriceId Id = new(Guid.CreateVersion7());
    private static readonly Money Price = new(100, new Currency("EUR"));
    private static readonly Money NewPrice = new(200, new Currency("EUR"));

    private readonly InMemoryStore _store = new();
    private readonly FakeUnitOfWork _unitOfWork = new();

    public SetPriceCommandHandlerTests()
    {
        var offer = Offer.Create(Sku, new ProductId("folio"), SkuAttributes.None, Now);
        offer.SetPrice(Id, Price, null, true, [], Now);
        _store.Add(offer);
    }

    [Fact]
    public async Task Handle_UpdateTimeBelowStoredPrecision_AppliesTheChange()
    {
        var price = _store.Offers.Single().Prices.Single();
        var command = Command(NewPrice, price.UpdatedAt.AddTicks(1));

        var result = await HandleAsync(command);

        Assert.False(result.IsFailure);
        Assert.Equal(NewPrice, _store.Offers.Single().Prices.Single().Price);
    }

    [Fact]
    public void Validate_TwoRoutesOfOneProvider_Fails()
    {
        var route = new ProviderRoute(new ProviderId("fake"), new ProviderItem("item"), true, 1);
        var command = Command(NewPrice, Now) with { Routes = [route, route] };

        var result = new SetPriceCommandValidator().Validate(command);

        Assert.Equal("bindings", Assert.Single(result.Errors).PropertyName);
    }

    private static SetPriceCommand Command(Money price, DateTimeOffset? updatedAt)
    {
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), Now, Now.AddMinutes(5), true, true, true);

        return new SetPriceCommand(Id, Sku, price, null, true, [], updatedAt, actor);
    }

    private async Task<Result<Unit>> HandleAsync(SetPriceCommand command)
    {
        var handler = new SetPriceCommandHandler(_store, _store, _unitOfWork, new FakeTimeProvider(Now));

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
