using Billing.Application.Catalog.DeletePrice;
using Billing.Application.Tests.Support;
using Billing.Domain;
using Billing.Domain.Offers;
using Mediator;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Application.Tests.Catalog;

public sealed class DeletePriceCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly Money Price = new(100, new Currency("EUR"));

    private readonly InMemoryStore _store = new();

    public DeletePriceCommandHandlerTests()
    {
        var offer = Offer.Create(new SkuId("sku"), new ProductId("folio"), SkuAttributes.None, Now);
        offer.SetPrice(new PriceId(Guid.CreateVersion7()), Price, null, true, [], Now);
        _store.Add(offer);
    }

    [Fact]
    public async Task Handle_UnknownPrice_ReturnsPriceNotFound()
    {
        var command = new DeletePriceCommand(new PriceId(Guid.CreateVersion7()));
        var handler = new DeletePriceCommandHandler(_store, new FakeUnitOfWork(), new FakeTimeProvider(Now));

        var result = await handler.Handle(command, TestContext.Current.CancellationToken);

        Assert.IsType<Failure.PriceNotFound>(result.Failure());
        Assert.Single(_store.Offers.Single().Prices);
    }
}
