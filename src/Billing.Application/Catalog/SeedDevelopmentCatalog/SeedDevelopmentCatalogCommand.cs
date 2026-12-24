using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;
using Mediator;

namespace Billing.Application.Catalog.SeedDevelopmentCatalog;

public sealed record SeedDevelopmentCatalogCommand : ICommand<Result<Unit>>;

internal sealed class SeedDevelopmentCatalogCommandHandler(
    IOfferRepository offers,
    IPaymentProviderRepository providers,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ICommandHandler<SeedDevelopmentCatalogCommand, Result<Unit>>
{
    private const int PriceMinorUnits = 4900;
    private const int Priority = 1;
    private static readonly ProductId Product = new("folio");
    private static readonly SkuId Sku = new("folio.pro.v1.seats-1");
    private static readonly Currency Euro = new("EUR");
    private static readonly ProviderItem Item = new("folio-pro-v1-seats-1");

    public async ValueTask<Result<Unit>> Handle(
        SeedDevelopmentCatalogCommand command,
        CancellationToken cancellationToken
    )
    {
        var provider = await unitOfWork.ExecuteAsync(RegisterProviderAsync, cancellationToken);
        if (provider is not TransactionOutcome<Unit>.Committed)
            return new Failure.ConcurrentUpdate();

        var offer = await unitOfWork.ExecuteAsync(CreateOfferAsync, cancellationToken);

        return offer switch
        {
            TransactionOutcome<Unit>.Committed => new Success<Unit>(Unit.Value),
            TransactionOutcome<Unit>.Conflicted or TransactionOutcome<Unit>.Duplicated =>
                new Failure.ConcurrentUpdate()
        };
    }

    private async Task<Unit> RegisterProviderAsync(CancellationToken cancellationToken)
    {
        var registered = await providers.LoadForRegistrationAsync(PaymentProvider.Fake, cancellationToken);
        if (registered is null)
            providers.Add(PaymentProvider.Register(PaymentProvider.Fake, Priority, [Euro], clock.UtcNow));

        return Unit.Value;
    }

    private async Task<Unit> CreateOfferAsync(CancellationToken cancellationToken)
    {
        var existing = await offers.LoadForCreationAsync(Sku, cancellationToken);
        if (existing is not null)
            return Unit.Value;

        var now = clock.UtcNow;
        var attributes = new SkuAttributes([new SkuAttribute("major", "1"), new SkuAttribute("seats", "1")]);
        var offer = Offer.Create(Sku, Product, attributes, now);
        var priceId = new PriceId(clock.NewGuid());
        offer.AddPrice(priceId, new Money(PriceMinorUnits, Euro), null, now);
        offer.AddProviderItem(priceId, PaymentProvider.Fake, Item, Priority, now);
        offers.Add(offer);

        return Unit.Value;
    }
}
