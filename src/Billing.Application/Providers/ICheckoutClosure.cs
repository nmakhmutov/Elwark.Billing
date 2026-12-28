using Billing.Domain;

namespace Billing.Application.Providers;

public interface ICheckoutClosure
{
    ProviderId Id { get; }

    Task<ProviderOrderId?> ConfirmClosedUnpaidAsync(CheckoutId id, CancellationToken cancellationToken);
}
