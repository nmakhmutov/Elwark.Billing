using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class OrderReader(BillingDbContext context) : IOrderReader
{
    public Task<bool> HasOpenRefundAsync(CheckoutId checkout, CancellationToken cancellationToken) =>
        context.Set<Order>()
            .AnyAsync(order => order.CheckoutId == checkout && order.RefundCheckStatus != RefundCheckStatus.None,
                cancellationToken);

    public Task<bool> IsReversedAsync(CheckoutId checkout, CancellationToken cancellationToken) =>
        context.Set<Order>()
            .AsNoTracking()
            .AnyAsync(
                order => order.CheckoutId == checkout && order.Status == OrderStatus.Reversed,
                cancellationToken
            );
}
