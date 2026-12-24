namespace Billing.Application.Delivery;

public closed record DeliveryResult
{
    public sealed record Acknowledged : DeliveryResult;

    public sealed record Failed(string Status) : DeliveryResult
    {
        public static Failed Create(string status) =>
            new(status);
    }

    public sealed record Rejected(string Status) : DeliveryResult
    {
        public static Rejected Create(string status) =>
            new(status);
    }

    public sealed record CredentialsRefused(string Status) : DeliveryResult
    {
        public static CredentialsRefused Create(string status) =>
            new(status);
    }

    public sealed record NotContacted(string Status) : DeliveryResult
    {
        public static NotContacted Create(string status) =>
            new(status);
    }
}
