namespace Elwark.Contracts.Billing.Maintenance.V1;

public sealed partial class ClearExpiredCheckoutUrlsResponse
{
    public static ClearExpiredCheckoutUrlsResponse From(long cleared) =>
        new() { ClearedCount = cleared };
}
