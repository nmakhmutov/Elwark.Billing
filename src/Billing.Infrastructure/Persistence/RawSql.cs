using Billing.Application.Payments;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Billing.Infrastructure.Persistence;

internal static class RawSql
{
    extension(DatabaseFacade database)
    {
        internal Task<int> LockAdvisoryAsync(AdvisoryLockKey key, CancellationToken cancellationToken) =>
            database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key.Class}, {key.Object})", cancellationToken);

        internal IQueryable<ReviewEventRecord> ReviewEvents() =>
            database.SqlQuery<ReviewEventRecord>(
                $"""
                SELECT e.id, e.provider_id, e.kind, e.review_reason, e.provider_order_id, e.checkout_id,
                    o.id AS order_id, e.amount_minor, e.currency,
                    CASE WHEN e.received_at BETWEEN {ReadableTimestamps.Earliest} AND {ReadableTimestamps.Latest}
                        THEN e.received_at END AS received_at,
                    CASE WHEN e.processed_at BETWEEN {ReadableTimestamps.Earliest} AND {ReadableTimestamps.Latest}
                        THEN e.processed_at END AS processed_at
                FROM provider_events AS e
                LEFT JOIN orders AS o
                    ON o.provider_id = e.provider_id AND o.provider_order_id = e.provider_order_id
                WHERE e.status = {(int)ProviderEventStatus.Review}
                """
            );
    }
}
