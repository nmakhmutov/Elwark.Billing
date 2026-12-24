using Billing.Application.Providers;
using Billing.Domain;

namespace Billing.Integration.Tests.Support;

internal sealed class RejectingProvider : IPaymentProvider
{
    public static ProviderId Name { get; } = new("rejecting");

    public ProviderId Id => Name;

    public bool IsCheckoutIdempotent => true;

    public Task<ProviderCheckoutResult> CreateCheckoutAsync(
        ProviderCheckoutRequest request,
        CancellationToken cancellationToken
    ) =>
        Task.FromResult<ProviderCheckoutResult>(new ProviderCheckoutResult.Rejected());
}
