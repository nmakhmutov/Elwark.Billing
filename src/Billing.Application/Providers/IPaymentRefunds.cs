using Billing.Domain;

namespace Billing.Application.Providers;

public interface IPaymentRefunds
{
    ProviderId Id { get; }

    Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken cancellationToken);
}
