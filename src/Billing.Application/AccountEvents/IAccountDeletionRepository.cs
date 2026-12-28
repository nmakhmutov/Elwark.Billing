using Billing.Domain;

namespace Billing.Application.AccountEvents;

public interface IAccountDeletionRepository
{
    Task<AccountDeletionResult> RecordAsync(
        EventId eventId,
        AccountId accountId,
        DateTimeOffset occurredAt,
        DateTimeOffset receivedAt,
        CancellationToken cancellationToken
    );
}
