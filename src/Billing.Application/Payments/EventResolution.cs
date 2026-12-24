namespace Billing.Application.Payments;

public closed record EventResolution
{
    public sealed record Processed : EventResolution;

    public sealed record Held : EventResolution;

    public sealed record SetAside(ReviewReason Reason) : EventResolution
    {
        public static SetAside Create(ReviewReason reason) =>
            new(reason);
    }
}
