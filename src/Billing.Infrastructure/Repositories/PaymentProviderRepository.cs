using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Repositories;

internal sealed class PaymentProviderRepository(BillingDbContext context) : IPaymentProviderRepository
{
    public async Task<IReadOnlyList<PaymentProvider>> LoadSharedAsync(
        IReadOnlyList<ProviderId> ids,
        CancellationToken cancellationToken
    )
    {
        var providers = await context.Set<PaymentProvider>()
            .AsNoTracking()
            .ForShare()
            .Where(provider => ids.Contains(provider.Id))
            .OrderBy(provider => provider.Id)
            .ToListAsync(cancellationToken);

        return providers;
    }

    public async Task<PaymentProvider?> LoadForRegistrationAsync(ProviderId id, CancellationToken cancellationToken)
    {
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForProvider(id), cancellationToken);
        var providers = await LoadSharedAsync([id], cancellationToken);

        return providers.SingleOrDefault();
    }

    public async Task<PaymentProvider?> LoadForUpdateAsync(ProviderId id, CancellationToken cancellationToken)
    {
        await context.Database.LockAdvisoryAsync(AdvisoryLockKey.ForProvider(id), cancellationToken);
        var provider = await context.Set<PaymentProvider>()
            .ForUpdate()
            .SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);

        return provider;
    }

    public void Add(PaymentProvider provider) =>
        context.Add(provider);
}
