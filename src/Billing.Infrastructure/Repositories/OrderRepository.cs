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

    public Task<Order?> LoadAsync(OrderId id, CancellationToken cancellationToken) =>
        context.Set<Order>()
            .ForUpdate()
            .SingleOrDefaultAsync(order => order.Id == id, cancellationToken);

    public Task<Order?> LoadAsync(
        ProviderId provider,
        ProviderOrderId orderId,
        CancellationToken cancellationToken
    ) =>
        context.Set<Order>()
            .ForUpdate()
            .SingleOrDefaultAsync(
                order => order.ProviderId == provider && order.ProviderOrderId == orderId,
                cancellationToken
            );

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
