using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Domain.Checkouts;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class ExpiredCheckoutUrlRepository(BillingDbContext context) : IExpiredCheckoutUrlRepository
{
    public async Task<int> ClearAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var claimed = await context.Set<Checkout>()
            .Where(checkout => checkout.Url != null && checkout.ExpiresAt <= now)
            .OrderBy(checkout => checkout.ExpiresAt)
            .Take(limit)
            .Select(checkout => checkout.Id)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (claimed.IsEmpty)
            return 0;

        var cleared = await context.Set<Checkout>()
            .Where(checkout => claimed.Contains(checkout.Id))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(checkout => checkout.Url, (HostedUrl?)null)
                    .SetProperty(checkout => checkout.UpdatedAt, now),
                cancellationToken
            );

        return cleared;
    }
}
