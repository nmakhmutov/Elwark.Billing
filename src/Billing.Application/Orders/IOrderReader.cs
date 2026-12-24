using Billing.Domain;

namespace Billing.Application.Orders;

public interface IOrderReader
{
    Task<bool> IsReversedAsync(CheckoutId checkout, CancellationToken cancellationToken);
}
