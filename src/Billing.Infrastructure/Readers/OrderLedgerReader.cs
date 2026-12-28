using System.Linq.Expressions;
using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class OrderLedgerReader(BillingDbContext context) : IOrderLedgerReader
{
    private static readonly Expression<Func<Order, OrderDetails>> Projection = order => new OrderDetails(
        order.Id,
        order.AccountId,
        order.Sku,
        order.Price,
        order.Status,
        order.Attributes,
        order.ProviderId,
        order.ProviderItem,
        order.PriceId,
        order.ProviderOrderId,
        null
    );

    public async Task<IReadOnlyList<OrderDetails>> ListAsync(
        OrderId? after,
        int count,
        CancellationToken cancellationToken
    )
    {
        var orders = context.Set<Order>().AsNoTracking();
        if (after is { } last)
            orders = orders.Where(order => EF.Functions.LessThan(
                ValueTuple.Create(order.Id),
                ValueTuple.Create(last)
            ));

        var page = await orders
            .OrderByDescending(order => order.Id)
            .Take(count)
            .Select(Projection)
            .ToListAsync(cancellationToken);

        return page;
    }

    public async Task<OrderDetails?> FindAsync(OrderId id, CancellationToken cancellationToken)
    {
        var orders = context.Set<Order>()
            .AsNoTracking()
            .Where(order => order.Id == id);
        var unresolved = orders.Where(order => order.RefundCheckStatus != RefundCheckStatus.None);
        var pending = RefundReviewReader.Project(unresolved);
        var found = await orders.Select(Projection)
            .Select(order => new { Details = order, Refund = pending.FirstOrDefault() })
            .SingleOrDefaultAsync(cancellationToken);

        return found is null ? null : found.Details with { PendingRefund = found.Refund };
    }

    public async Task<IReadOnlyList<PaymentEventDetails>?> ListEventsAsync(
        OrderId orderId,
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var order = await context.Set<Order>()
            .AsNoTracking()
            .Where(order => order.Id == orderId)
            .Select(order => new { order.ProviderId, order.ProviderOrderId })
            .SingleOrDefaultAsync(cancellationToken);
        if (order is null) return null;

        var events = await context.Set<ProviderEventRow>()
            .AsNoTracking()
            .Where(row => row.ProviderId == order.ProviderId && row.ProviderOrderId == order.ProviderOrderId)
            .OrderBy(row => row.ReceivedAt)
            .ThenBy(row => row.Id)
            .Skip(offset)
            .Take(count)
            .Select(row => new PaymentEventDetails(row.Id, row.Status))
            .ToListAsync(cancellationToken);

        return events;
    }
}
