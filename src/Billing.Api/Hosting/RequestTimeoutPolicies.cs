namespace Billing.Api.Hosting;

internal static class RequestTimeoutPolicies
{
    public const string Checkout = "checkout";
    public const string Maintenance = "maintenance";
    public const string Webhook = "webhook";
}
