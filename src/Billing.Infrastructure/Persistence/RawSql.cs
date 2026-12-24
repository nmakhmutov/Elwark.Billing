using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Billing.Infrastructure.Persistence;

internal static class RawSql
{
    extension(DatabaseFacade database)
    {
        internal Task<int> LockAdvisoryAsync(AdvisoryLockKey key, CancellationToken cancellationToken) =>
            database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({key.Class}, {key.Object})", cancellationToken);
    }
}
