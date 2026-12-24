namespace Billing.Application.Maintenance.ClearExpiredCheckoutUrls;

public interface IExpiredCheckoutUrlRepository
{
    Task<int> ClearAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);
}
