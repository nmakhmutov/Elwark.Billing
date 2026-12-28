using Billing.Application.Catalog.ListOffers;
using Billing.Domain;

namespace Billing.Application.Catalog;

public interface IOfferReader
{
    Task<IReadOnlyList<ListedOffer>> ListAsync(
        ProductId productId,
        Country? country,
        int offset,
        int count,
        CancellationToken cancellationToken
    );
}
