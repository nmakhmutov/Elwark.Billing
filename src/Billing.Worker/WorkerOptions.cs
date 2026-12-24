using System.ComponentModel.DataAnnotations;

namespace Billing.Worker;

internal sealed class WorkerOptions
{
    public const string SectionPath = "Worker";

    private const string ShortestInterval = "00:00:01";
    private const string LongestInterval = "7.00:00:00";

    [Range(typeof(TimeSpan), ShortestInterval, LongestInterval)]
    public TimeSpan ClearExpiredCheckoutUrlsInterval { get; init; } = TimeSpan.FromMinutes(5);

    [Range(typeof(TimeSpan), ShortestInterval, LongestInterval)]
    public TimeSpan ProcessProviderEventsInterval { get; init; } = TimeSpan.FromMinutes(1);

    [Range(typeof(TimeSpan), ShortestInterval, LongestInterval)]
    public TimeSpan DeliverBillingEventsInterval { get; init; } = TimeSpan.FromSeconds(30);
}
