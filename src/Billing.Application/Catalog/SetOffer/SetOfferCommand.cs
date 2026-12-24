using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Mediator;

namespace Billing.Application.Catalog.SetOffer;

public sealed record SetOfferCommand(
    SkuId Sku,
    ProductId ProductId,
    SkuAttributes Attributes,
    bool Active,
    DateTimeOffset? UpdatedAt
) : ICommand<Result<Unit>>;

internal sealed class SetOfferCommandHandler(IOfferRepository offers, IUnitOfWork unitOfWork, TimeProvider clock)
    : ChangeCommandHandler<SetOfferCommand>(unitOfWork)
{
    protected override Task<TransactionStep<Result<Unit>>> ApplyAsync(
        SetOfferCommand command,
        CancellationToken cancellationToken
    ) =>
        command.UpdatedAt is { } expected
            ? ReviseAsync(command, expected.ToStoredPrecision(), cancellationToken)
            : CreateAsync(command, cancellationToken);

    private async Task<TransactionStep<Result<Unit>>> CreateAsync(
        SetOfferCommand command,
        CancellationToken cancellationToken
    )
    {
        var existing = await offers.LoadForCreationAsync(command.Sku, cancellationToken);
        if (existing is not null)
            return Refused(new Failure.OfferExists());

        var now = clock.UtcNow;
        var offer = Offer.Create(command.Sku, command.ProductId, command.Attributes, now);
        offer.Revise(command.ProductId, command.Attributes, command.Active, now);
        offers.Add(offer);

        return Applied();
    }

    private async Task<TransactionStep<Result<Unit>>> ReviseAsync(
        SetOfferCommand command,
        DateTimeOffset expected,
        CancellationToken cancellationToken
    )
    {
        var offer = await offers.LoadForUpdateAsync(command.Sku, cancellationToken);
        if (offer is null)
            return Refused(new Failure.SkuNotFound());

        if (offer.UpdatedAt != expected)
            return Refused(new Failure.ConcurrentUpdate());

        var revised = offer.Revise(command.ProductId, command.Attributes, command.Active, clock.UtcNow);

        return revised switch
        {
            ReviseOfferResult.Revised or ReviseOfferResult.Unchanged => Applied(),
            ReviseOfferResult.ProductImmutable => Refused(new Failure.ProductImmutable())
        };
    }
}
