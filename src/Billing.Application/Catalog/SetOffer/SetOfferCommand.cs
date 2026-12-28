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
    DateTimeOffset? UpdatedAt,
    WriteOperator Operator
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
        var now = clock.UtcNow;
        if (!command.Operator.CanWrite(now))
            return Refused(new Failure.WriteOperatorDenied());

        if (existing is not null)
            return Refused(new Failure.OfferExists());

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
        var now = clock.UtcNow;
        if (!command.Operator.CanWrite(now))
            return Refused(new Failure.WriteOperatorDenied());

        if (offer is null)
            return Refused(new Failure.SkuNotFound());

        if (offer.UpdatedAt != expected)
            return Refused(new Failure.ConcurrentUpdate());

        var revised = offer.Revise(command.ProductId, command.Attributes, command.Active, now);

        return revised switch
        {
            ReviseOfferResult.Revised or ReviseOfferResult.Unchanged => Applied(),
            ReviseOfferResult.ProductImmutable => Refused(new Failure.ProductImmutable())
        };
    }
}
