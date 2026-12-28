using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts;

public interface ICheckoutRepository
{
    Task<AccountId?> FindOwnerAsync(CheckoutId id, CancellationToken cancellationToken);

    Task<bool> LockActiveAccountAsync(AccountId accountId, CancellationToken cancellationToken);

    Task<Checkout?> LoadCurrentAsync(
        ProductId productId,
        AccountId accountId,
        IdempotencyKey idempotencyKey,
        CancellationToken cancellationToken
    );

    Task<Checkout?> LoadAsync(CheckoutId id, CancellationToken cancellationToken);

    void Add(Checkout checkout);
}
