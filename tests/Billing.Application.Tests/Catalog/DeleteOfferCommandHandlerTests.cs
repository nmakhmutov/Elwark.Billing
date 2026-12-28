using Billing.Application.Catalog.DeleteOffer;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Offers;
using Mediator;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Catalog;

public sealed class DeleteOfferCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly SkuId Sku = new("sku");
    private static readonly Money Price = new(100, new Currency("EUR"));

    private readonly InMemoryStore _store = new();

    public DeleteOfferCommandHandlerTests()
    {
        var offer = Offer.Create(Sku, new ProductId("folio"), SkuAttributes.None, Now);
        offer.SetPrice(new PriceId(Guid.CreateVersion7()), Price, null, false, [], Now);
        _store.Add(offer);
    }

    [Fact]
    public async Task Handle_OfferWithAnInactivePrice_ReturnsOfferHasPrices()
    {
        var actor = new WriteOperator(new AccountId(1234), Guid.NewGuid(), Now, Now.AddMinutes(5), true, true, true);
        var command = new DeleteOfferCommand(Sku, actor);

        var result = await HandleAsync(command);

        Assert.IsType<Failure.OfferHasPrices>(result.Failure());
        Assert.Single(_store.Offers);
    }

    private async Task<Result<Unit>> HandleAsync(DeleteOfferCommand command)
    {
        var handler = new DeleteOfferCommandHandler(_store, new FakeUnitOfWork(), new FakeTimeProvider(Now));

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        return result;
    }
}
