using Billing.Application.Payments;
using Billing.Domain;

namespace Billing.Application.AccountEvents;

public interface IAccountSettlementRepository
{
    Task<bool> HasOverdueReceiptsAsync(DateTimeOffset cutoff, CancellationToken cancellationToken);

    Task<int> PurgeReceiptsAsync(DateTimeOffset cutoff, int limit, CancellationToken cancellationToken);

    Task<AccountSettlement?> ClaimAsync(EventLease lease, CancellationToken cancellationToken);

    Task<bool> FinishAsync(
        AccountSettlement settlement,
        IReadOnlyDictionary<CheckoutId, ProviderOrderId> unpaid,
        IReadOnlySet<CheckoutId> checkedCheckouts,
        CancellationToken cancellationToken
    );
}

public sealed record AccountSettlement(AccountId AccountId, LeaseId LeaseId, IReadOnlyList<ClosingCheckout> Checkouts);

public sealed record ClosingCheckout(CheckoutId Id, ProviderId ProviderId);
