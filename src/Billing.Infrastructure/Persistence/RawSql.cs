using Billing.Application.Payments;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

internal static class RawSql
{
    extension(DatabaseFacade database)
    {
        internal Task<bool> IsRuntimeRoleAsync(string role, CancellationToken cancellationToken) =>
            database.SqlQuery<bool>($"""
                    SELECT EXISTS (
                        SELECT 1 FROM pg_roles
                        WHERE rolname = {role} AND rolname <> current_user AND rolname <> 'public'
                          AND NOT (rolsuper OR rolcreaterole OR rolcreatedb OR rolreplication OR rolbypassrls)
                          AND NOT has_schema_privilege(oid, 'public', 'CREATE')
                          AND NOT pg_has_role(oid, current_user, 'SET')
                    ) AS "Value"
                    """)
                .SingleAsync(cancellationToken);

        internal async Task GrantRuntimeAccessAsync(string role, CancellationToken cancellationToken)
        {
            using var identifiers = new NpgsqlCommandBuilder();
            var quotedRole = identifiers.QuoteIdentifier(role);
            await using var command = database.GetDbConnection().CreateCommand();
            command.Transaction = database.CurrentTransaction!.GetDbTransaction();
            command.CommandText = $"""
                GRANT USAGE ON SCHEMA public TO {quotedRole};
                GRANT SELECT, INSERT, UPDATE, DELETE ON TABLE
                    public.checkouts, public.offers, public.providers, public.orders, public.provider_events,
                    public.outbox, public.offer_prices, public.provider_items,
                    public.manual_refund_attempts, public.account_deletion_receipts,
                    public.account_deletion_jobs, public.fake_refunds, public.refund_check_limits TO {quotedRole};
                GRANT USAGE ON SEQUENCE public.outbox_sequence_seq TO {quotedRole};
                REVOKE ALL ON TABLE public."__EFMigrationsHistory" FROM {quotedRole};
                GRANT SELECT ON TABLE public."__EFMigrationsHistory" TO {quotedRole};
                """;

            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        internal Task<bool> HasRuntimeAccessAsync(CancellationToken cancellationToken) =>
            database.SqlQuery<bool>($"""
                    SELECT has_schema_privilege('public', 'USAGE') AND NOT has_schema_privilege('public', 'CREATE')
                        AND NOT has_table_privilege('public."__EFMigrationsHistory"', 'INSERT,UPDATE,DELETE,TRUNCATE')
                        AND NOT has_any_column_privilege('public."__EFMigrationsHistory"', 'INSERT,UPDATE')
                        AND NOT pg_has_role(
                            (SELECT relowner FROM pg_class WHERE oid = 'public."__EFMigrationsHistory"'::regclass),
                            'SET'
                        )
                        AND has_sequence_privilege('public.outbox_sequence_seq', 'USAGE')
                        AND NOT EXISTS (
                            SELECT 1 FROM unnest(ARRAY['checkouts','offers','providers','orders',
                                'provider_events','outbox','offer_prices','provider_items',
                                'manual_refund_attempts','account_deletion_receipts',
                                'account_deletion_jobs','fake_refunds','refund_check_limits']) AS t(name)
                            CROSS JOIN unnest(ARRAY['SELECT','INSERT','UPDATE','DELETE']) AS p(privilege)
                            WHERE NOT has_table_privilege('public.' || t.name, p.privilege)
                               OR has_table_privilege('public.' || t.name, 'TRUNCATE')
                        ) AS "Value"
                    """)
                .SingleAsync(cancellationToken);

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
