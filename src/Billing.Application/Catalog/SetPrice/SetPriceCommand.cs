using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Mediator;

namespace Billing.Application.Catalog.SetPrice;

public sealed record SetPriceCommand(
    PriceId PriceId,
    SkuId Sku,
    Money Price,
    Country? Country,
    bool Active,
    IReadOnlyList<ProviderRoute> Routes,
    DateTimeOffset? UpdatedAt,
    WriteOperator Operator
) : ICommand<Result<Unit>>;

internal sealed class SetPriceCommandHandler(
    IOfferRepository offers,
    IPaymentProviderRepository providers,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ChangeCommandHandler<SetPriceCommand>(unitOfWork)
{
    protected override async Task<Failure> ResolveDuplicateAsync(
        SetPriceCommand command,
        CancellationToken cancellationToken
    )
    {
        var holder = await offers.FindSkuAsync(command.PriceId, cancellationToken);

        return holder is { } sku && sku != command.Sku
            ? new Failure.SkuImmutable()
            : new Failure.PriceExists();
    }

    protected override async Task<TransactionStep<Result<Unit>>> ApplyAsync(
        SetPriceCommand command,
        CancellationToken cancellationToken
    )
    {
        var offer = await offers.LoadForUpdateAsync(command.Sku, cancellationToken);
        if (offer is null)
            return Refused(new Failure.SkuNotFound());

        var price = offer.Prices.SingleOrDefault(existing => existing.Id == command.PriceId);
        var holder = price is null ? await offers.FindSkuAsync(command.PriceId, cancellationToken) : null;
        if (holder is not null)
            return Refused(new Failure.SkuImmutable());

        var conflict = CheckPrecondition(price, command.UpdatedAt?.ToStoredPrecision());
        if (conflict is not null)
            return Refused(conflict);

        var known = await AreKnownAsync(command.Routes, cancellationToken);
        var now = clock.UtcNow;
        if (!command.Operator.CanWrite(now))
            return Refused(new Failure.WriteOperatorDenied());

        if (!known)
            return Refused(new Failure.UnknownProvider());

        var set = offer.SetPrice(
            command.PriceId,
            command.Price,
            command.Country,
            command.Active,
            command.Routes,
            now
        );

        return set switch
        {
            SetPriceResult.Added or SetPriceResult.Changed or SetPriceResult.Unchanged => Applied(),
            SetPriceResult.ActivePriceExists => Refused(new Failure.ActivePriceExists())
        };
    }

    private static Failure? CheckPrecondition(OfferPrice? price, DateTimeOffset? expected)
    {
        if (expected is null)
            return price is null ? null : new Failure.PriceExists();

        if (price is null)
            return new Failure.PriceNotFound();

        return price.UpdatedAt == expected ? null : new Failure.ConcurrentUpdate();
    }

    private async Task<bool> AreKnownAsync(IReadOnlyList<ProviderRoute> routes, CancellationToken cancellationToken)
    {
        if (routes.IsEmpty)
            return true;

        ProviderId[] ids = [.. routes.Select(route => route.ProviderId)];
        var known = await providers.LoadSharedAsync(ids, cancellationToken);

        return known.Count == ids.Length;
    }
}
