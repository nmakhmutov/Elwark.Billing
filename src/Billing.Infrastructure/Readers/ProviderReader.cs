using Billing.Application.Providers;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Readers;

internal sealed class ProviderReader(BillingDbContext context) : IProviderReader
{
    public async Task<IReadOnlyList<ProviderDetails>> ListAsync(
        int offset,
        int count,
        CancellationToken cancellationToken
    )
    {
        var rows = await context.Set<PaymentProvider>()
            .AsNoTracking()
            .OrderBy(provider => provider.Id)
            .Skip(offset)
            .Take(count)
            .Select(provider => new { provider.Id, provider.Enabled, provider.Priority, provider.Currencies })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => new ProviderDetails(row.Id, row.Enabled, row.Priority, row.Currencies))
            .ToArray();
    }
}
