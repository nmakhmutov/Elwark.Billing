using System.Net;
using System.Threading.RateLimiting;
using Billing.Api.Configuration;
using Microsoft.Extensions.Options;

namespace Billing.Api.Endpoints.Webhooks;

internal sealed class WebhookAdmission(IOptions<RequestLimitOptions> options) : IDisposable
{
    private readonly ConcurrencyLimiter _uploads = new(Slots(options.Value.WebhookUploads));
    private readonly ConcurrencyLimiter _events = new(Slots(options.Value.WebhookEvents));

    private readonly PartitionedRateLimiter<IPAddress> _networks =
        PartitionedRateLimiter.Create<IPAddress, IPAddress>(network => RateLimitPartition.GetConcurrencyLimiter(
            network,
            _ => Slots(options.Value.WebhookUploadsPerNetwork)
        ));

    public RateLimitLease EnterNetwork(IPAddress network) =>
        _networks.AttemptAcquire(network);

    public RateLimitLease EnterUpload() =>
        _uploads.AttemptAcquire();

    public RateLimitLease EnterEvent() =>
        _events.AttemptAcquire();

    public void Dispose()
    {
        _uploads.Dispose();
        _events.Dispose();
        _networks.Dispose();
    }

    private static ConcurrencyLimiterOptions Slots(int permits) =>
        new() { PermitLimit = permits, QueueLimit = 0 };
}
