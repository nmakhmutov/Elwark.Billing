using System.Linq.Expressions;
using Billing.Application.Receipts;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class ReceiptReader(BillingDbContext context) : IReceiptReader
{
    private static readonly Expression<Func<Order, PurchaseReceipt>> Projection = order => new PurchaseReceipt(
        order.Id,
        order.Sku,
        order.Price,
        order.PurchasedAt!.Value,
        order.Status == OrderStatus.Reversed
    );

    public async Task<IReadOnlyList<PurchaseReceipt>> ListAsync(
        AccountId accountId,
        ReceiptCursor? after,
        int count,
        CancellationToken cancellationToken
    )
    {
        var orders = Purchases(accountId);
        if (after is not null)
        {
            orders = orders.Where(order => EF.Functions.LessThan(
                ValueTuple.Create(order.PurchasedAt!.Value, order.Id),
                ValueTuple.Create(after.PurchasedAt, after.Id)
            ));
        }

        var receipts = await orders
            .OrderByDescending(order => order.PurchasedAt)
            .ThenByDescending(order => order.Id)
            .Take(count)
            .Select(Projection)
            .ToListAsync(cancellationToken);

        return receipts;
    }

    public Task<PurchaseReceipt?> FindAsync(AccountId accountId, OrderId id, CancellationToken cancellationToken) =>
        Purchases(accountId)
            .Where(order => order.Id == id)
            .Select(Projection)
            .SingleOrDefaultAsync(cancellationToken);

    private IQueryable<Order> Purchases(AccountId accountId) =>
        context.Set<Order>()
            .AsNoTracking()
            .Where(order => order.AccountId == accountId && order.PurchasedAt != null)
            .Where(order => !context.Set<AccountDeletionJob>().Any(row => row.AccountId == order.AccountId));
}
