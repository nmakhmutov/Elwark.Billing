namespace Billing.Application.Providers;

public closed record ProviderCheckoutResult
{
    public sealed record Created(Uri Url) : ProviderCheckoutResult
    {
        public static Created Create(Uri url) =>
            new(url);
    }

    public sealed record Rejected : ProviderCheckoutResult;

    public sealed record Uncertain : ProviderCheckoutResult;
}
