using Billing.Domain;

namespace Billing.Application.Providers;

public interface IProviderReader
{
    Task<IReadOnlyList<ProviderDetails>> ListAsync(int offset, int count, CancellationToken cancellationToken);
}

public sealed record ProviderDetails(ProviderId Id, bool Enabled, int Priority, IReadOnlyList<Currency> Currencies);
