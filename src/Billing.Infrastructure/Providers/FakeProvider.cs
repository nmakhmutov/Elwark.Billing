using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.PaymentProviders;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeProvider(IOptions<FakeProviderOptions> options) : IPaymentProvider
{
    public ProviderId Id => PaymentProvider.Fake;

    public bool IsCheckoutIdempotent => true;

    public Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    )
    {
        var url = new Uri(new Uri(options.Value.PublicOrigin), $"fake-checkout/{request.CheckoutId}");

        return Task.FromResult<ProviderCheckoutResult>(ProviderCheckoutResult.Created.Create(url));
    }
}
