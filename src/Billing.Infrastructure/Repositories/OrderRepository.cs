using Billing.Application.Orders;
using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class OrderRepository(BillingDbContext context) : IOrderRepository
{
    public async Task LockAsync(ProviderId provider, ProviderOrderId orderId, CancellationToken cancellationToken) =>
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForOrder(provider, orderId), cancellationToken);

    public async Task<IReadOnlyList<Order>> LoadLinkedAsync(
        ProviderId provider, CheckoutId checkout, CancellationToken cancellationToken
    )
    {
        var orders = await context.Set<Order>()
            .Where(order => order.ProviderId == provider && order.CheckoutId == checkout)
            .OrderBy(order => order.Id)
            .ForUpdate()
            .ToListAsync(cancellationToken);

        return orders;
    }

    public async Task<Order?> LoadForRefundAsync(OrderId id, CancellationToken cancellationToken)
    {
        var key = await context.Set<Order>()
            .Where(order => order.Id == id)
            .Select(order => new { order.ProviderId, order.ProviderOrderId })
            .SingleOrDefaultAsync(cancellationToken);
        if (key is null)
            return null;

        await LockAsync(key.ProviderId, key.ProviderOrderId, cancellationToken);
        var order = await LoadAsync(id, cancellationToken);

        return order;
    }

    public async Task<Order?> LoadAsync(OrderId id, CancellationToken cancellationToken)
    {
        var order = await context.Set<Order>()
            .ForUpdate()
            .SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

        if (order is not null)
            await context.Entry(order).Collection(x => x.ManualRefundAttempts).LoadAsync(cancellationToken);

        return order;
    }

    public async Task<Order?> LoadAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    )
    {
        var order = await context.Set<Order>()
            .ForUpdate()
            .SingleOrDefaultAsync(row => row.ProviderId == provider && row.ProviderOrderId == orderId, cancellationToken);
        if (order is not null)
            await context.Entry(order).Collection(row => row.ManualRefundAttempts).LoadAsync(cancellationToken);

        return order;
    }

    public Task<AccountId?> FindBuyerAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    ) =>
        context.Set<Order>()
            .Where(order => order.ProviderId == provider && order.ProviderOrderId == orderId)
            .Select(order => order.AccountId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<CheckoutId?> FindCheckoutAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    )
    {
        var holders = await context.Set<Order>()
            .AsNoTracking()
            .Where(order => order.ProviderId == provider && order.ProviderOrderId == orderId)
            .Select(order => order.CheckoutId)
            .ToListAsync(cancellationToken);

        return holders.IsEmpty ? null : holders[0];
    }

    public void Add(Order order) =>
        context.Add(order);
}
