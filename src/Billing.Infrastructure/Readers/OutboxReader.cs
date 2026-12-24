using Billing.Application.Delivery;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class OutboxReader(BillingDbContext context) : IOutboxReader
{
    public async Task<IReadOnlyList<OutboxBacklog>> ReadBacklogAsync(CancellationToken cancellationToken)
    {
        var groups = await context.Set<OutboxRow>()
            .AsNoTracking()
            .GroupBy(row => row.ProductId)
            .Select(group => new
            {
                ProductId = group.Key,
                Count = group.LongCount(),
                Oldest = group.Min(row => row.OccurredAt)
            })
            .ToListAsync(cancellationToken);

        return groups
            .Select(group => new OutboxBacklog(group.ProductId, group.Count, group.Oldest))
            .ToArray();
    }
}
