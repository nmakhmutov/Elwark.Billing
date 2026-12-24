namespace Billing.Api.Hosting;

internal static class RateLimitPolicies
{
    public const string Checkout = "checkout";
    public const string Grpc = "grpc";
    public const string Receipts = "receipts";
    public const string Webhook = "webhook";
}
