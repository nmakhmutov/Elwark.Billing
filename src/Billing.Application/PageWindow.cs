namespace Billing.Application;

public sealed record PageWindow(int Offset, int Limit)
{
    public const int DefaultLimit = 25;
    public const int MaximumLimit = 100;
    public const int MaximumOffset = 1_000_000;
}
