using Billing.Application.Payments;
using Billing.Domain;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class ReviewEventReader(BillingDbContext context) : IReviewEventReader
{
    public async Task<IReadOnlyList<ReviewEventDetails>> ListAsync(
        ReviewReason? reason,
        EventId? after,
        int count,
        CancellationToken cancellationToken
    )
    {
        var events = context.Database.ReviewEvents();
        if (reason is { } wanted)
        {
            var stored = (int)wanted;
            events = events.Where(row => row.ReviewReason == stored);
        }

        if (after is { } last)
        {
            var cursor = last.Value;
            events = events.Where(row => EF.Functions.LessThan(
                ValueTuple.Create(row.Id),
                ValueTuple.Create(cursor)
            ));
        }

        var page = await events
            .OrderByDescending(row => row.Id)
            .Take(count)
            .ToListAsync(cancellationToken);

        return page
            .Select(row => row.ToDetails())
            .ToArray();
    }
}
