using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Persistence;

internal static class RowLockQueryExtensions
{
    extension<T>(IQueryable<T> query)
    {
        internal IQueryable<T> ForUpdate() =>
            query.TagWith(RowLockInterceptor.ForUpdateTag);

        internal IQueryable<T> ForShare() =>
            query.TagWith(RowLockInterceptor.ForShareTag);

        internal IQueryable<T> SkipLocked() =>
            query.TagWith(RowLockInterceptor.SkipLockedTag);
    }
}
