using Billing.Application.Payments;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeCheckoutClosure(BillingDbContext context) : ICheckoutClosure
{
    public ProviderId Id => PaymentProvider.Fake;

    public async Task<ProviderOrderId?> ConfirmClosedUnpaidAsync(CheckoutId id, CancellationToken cancellationToken)
    {
        var closed = await context.Set<Checkout>()
            .AnyAsync(
                checkout => checkout.Id == id && checkout.ProviderId == Id
                    && checkout.Status != CheckoutStatus.Completed
                    && context.Set<AccountDeletionJob>().Any(job => job.AccountId == checkout.AccountId),
                cancellationToken
            );
        if (!closed)
            return null;

        var order = FakeProvider.OrderOf(id);
        var money = await context.Set<ProviderEventRow>()
            .AnyAsync(row => row.ProviderId == Id && (row.CheckoutId == id || row.ProviderOrderId == order)
                && row.Kind != ProviderEventKind.Declined, cancellationToken);

        return money ? null : order;
    }
}
