using Billing.Domain;
using Billing.Domain.PaymentProviders;

namespace Billing.Application.Providers;

public interface IPaymentProviderRepository
{
    Task<IReadOnlyList<PaymentProvider>> LoadSharedAsync(
        IReadOnlyList<ProviderId> ids,
        CancellationToken cancellationToken
    );

    Task<PaymentProvider?> LoadForRegistrationAsync(ProviderId id, CancellationToken cancellationToken);

    Task<PaymentProvider?> LoadForUpdateAsync(ProviderId id, CancellationToken cancellationToken);

    void Add(PaymentProvider provider);
}
