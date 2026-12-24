using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Offers;
using Mediator;

namespace Billing.Application.Catalog.DeletePrice;

public sealed record DeletePriceCommand(PriceId PriceId) : ICommand<Result<Unit>>;

internal sealed class DeletePriceCommandHandler(IOfferRepository offers, IUnitOfWork unitOfWork, TimeProvider clock)
    : ChangeCommandHandler<DeletePriceCommand>(unitOfWork)
{
    protected override async Task<TransactionStep<Result<Unit>>> ApplyAsync(
        DeletePriceCommand command,
        CancellationToken cancellationToken
    )
    {
        var sku = await offers.FindSkuAsync(command.PriceId, cancellationToken);
        var offer = sku is { } found ? await offers.LoadForUpdateAsync(found, cancellationToken) : null;
        if (offer is null)
            return Refused(new Failure.PriceNotFound());

        var removed = offer.RemovePrice(command.PriceId, clock.UtcNow);
        if (removed is not RemovePriceResult.Removed { Price: var price })
            return Refused(new Failure.PriceNotFound());

        offers.Remove(price);

        return Applied();
    }
}
