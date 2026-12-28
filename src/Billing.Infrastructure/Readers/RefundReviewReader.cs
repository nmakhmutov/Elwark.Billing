using Billing.Application.Payments.RefundChecks;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class RefundReviewReader(BillingDbContext context) : IRefundReviewReader
{
    public async Task<IReadOnlyList<RefundReviewItem>> ListAsync(
        DateTimeOffset now,
        int limit,
        CancellationToken cancellationToken,
        RefundReviewCursor? after = null
    )
    {
        var cutoff = now - Order.RefundReviewAge;
        var query = context.Set<Order>()
            .AsNoTracking()
            .Where(order => order.RefundCheckStatus != RefundCheckStatus.None
                && (order.RefundCheckStatus == RefundCheckStatus.Review || order.RefundRequestedAt <= cutoff));
        if (after is { } cursor)
            query = query.Where(order => EF.Functions.GreaterThan(
                ValueTuple.Create(order.RefundRequestedAt!.Value, order.Id),
                ValueTuple.Create(cursor.RequestedAt, cursor.OrderId)
            ));

        var ordered = query
            .OrderBy(order => order.RefundRequestedAt)
            .ThenBy(order => order.Id)
            .Take(limit);
        var due = await Project(ordered).ToListAsync(cancellationToken);

        return due;
    }

    internal static IQueryable<RefundReviewItem> Project(IQueryable<Order> orders) =>
        orders.Select(order => new RefundReviewItem(
            order.Id,
            order.ProviderId,
            order.ProviderOrderId,
            order.Price,
            order.RefundRequestedAt!.Value,
            order.RefundCheckStatus,
            order.RefundReviewReason,
            order.NextRefundCheckAt,
            order.LastRefundCheckAt,
            order.ManualRefundAttempts.Max(attempt => attempt.Sequence),
            order.ManualRefundAttempts
                .OrderByDescending(attempt => attempt.Sequence)
                .Select(attempt => attempt.Outcome)
                .First(),
            order.UpdatedAt
        ));
}
