using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Persistence.Repositories;

internal sealed class ExpiredCheckoutUrlRepository(BillingDbContext context) : IExpiredCheckoutUrlRepository
{
    public async Task<int> ClearAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var claimed = await context.Set<CheckoutRow>()
            .Where(checkout => checkout.Url != null && checkout.ExpiresAt <= now)
            .OrderBy(checkout => checkout.ExpiresAt)
            .Take(limit)
            .Select(checkout => checkout.Id)
            .SkipLocked()
            .ToListAsync(cancellationToken);
        if (claimed.IsEmpty)
            return 0;

        var cleared = await context.Set<CheckoutRow>()
            .Where(checkout => claimed.Contains(checkout.Id))
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(checkout => checkout.Url, (string?)null)
                    .SetProperty(checkout => checkout.UpdatedAt, now),
                cancellationToken
            );

        return cleared;
    }
}
