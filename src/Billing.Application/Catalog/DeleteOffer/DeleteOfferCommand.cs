using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Catalog.DeleteOffer;

public sealed record DeleteOfferCommand(SkuId Sku, WriteOperator Operator) : ICommand<Result<Unit>>;

internal sealed class DeleteOfferCommandHandler(IOfferRepository offers, IUnitOfWork unitOfWork, TimeProvider clock)
    : ChangeCommandHandler<DeleteOfferCommand>(unitOfWork)
{
    protected override async Task<TransactionStep<Result<Unit>>> ApplyAsync(
        DeleteOfferCommand command,
        CancellationToken cancellationToken
    )
    {
        var offer = await offers.LoadForUpdateAsync(command.Sku, cancellationToken);
        if (!command.Operator.CanWrite(clock.UtcNow))
            return Refused(new Failure.WriteOperatorDenied());

        if (offer is null)
            return Refused(new Failure.SkuNotFound());

        if (!offer.CanBeDeleted)
            return Refused(new Failure.OfferHasPrices());

        offers.Remove(offer);

        return Applied();
    }
}
