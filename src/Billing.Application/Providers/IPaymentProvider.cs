using Billing.Domain;

namespace Billing.Application.Providers;

public interface IPaymentProvider
{
    ProviderId Id { get; }

    bool IsCheckoutIdempotent { get; }

    Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    );
}
