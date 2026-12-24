using Billing.Domain;
using Mediator;

namespace Billing.Application.Catalog.DeleteOffer;

public sealed record DeleteOfferCommand(SkuId Sku) : ICommand<Result<Unit>>;

internal sealed class DeleteOfferCommandHandler(IOfferRepository offers, IUnitOfWork unitOfWork)
    : ChangeCommandHandler<DeleteOfferCommand>(unitOfWork)
{
    protected override async Task<TransactionStep<Result<Unit>>> ApplyAsync(
        DeleteOfferCommand command,
        CancellationToken cancellationToken
    )
    {
        var offer = await offers.LoadForUpdateAsync(command.Sku, cancellationToken);
        if (offer is null)
            return Refused(new Failure.SkuNotFound());

        if (!offer.CanBeDeleted)
            return Refused(new Failure.OfferHasPrices());

        offers.Remove(offer);

        return Applied();
    }
}
