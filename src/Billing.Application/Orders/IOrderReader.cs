using Billing.Domain;

namespace Billing.Application.Orders;

public interface IOrderReader
{
    Task<bool> HasOpenRefundAsync(CheckoutId checkout, CancellationToken cancellationToken);

    Task<bool> IsReversedAsync(CheckoutId checkout, CancellationToken cancellationToken);
}
