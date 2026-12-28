using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeRefundProvider(DbContextOptions<BillingDbContext> options) : IPaymentRefunds, IPaymentRefundStatus
{
    public ProviderId Id => PaymentProvider.Fake;

    public TimeSpan MinimumInterval => TimeSpan.FromSeconds(1);

    public async Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
    {
        await using var ledger = new BillingDbContext(options);
        var refund = await LookupAsync(ledger, request, cancellationToken);
        if (refund is null)
        {
            refund = FakeRefund.Record(request);
            ledger.Add(refund);
            await ledger.SaveChangesAsync(cancellationToken);
        }

        return ProviderRefundResult.Accepted.Create(refund.Receipt());
    }

    public async Task<ProviderRefundObservation> ReadAsync(ProviderRefundRequest request, CancellationToken cancellationToken)
    {
        await using var ledger = new BillingDbContext(options);
        var refund = await LookupAsync(ledger, request, cancellationToken);

        return refund is null ? new ProviderRefundObservation.NotFound() : refund.Receipt();
    }

    private static Task<FakeRefund?> LookupAsync(
        BillingDbContext ledger, ProviderRefundRequest request, CancellationToken cancellationToken
    ) =>
        ledger.Set<FakeRefund>()
            .AsNoTracking()
            .SingleOrDefaultAsync(row => row.OrderId == request.OrderId && row.Sequence == request.Sequence, cancellationToken);
}
