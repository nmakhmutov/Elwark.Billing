using Microsoft.Extensions.Hosting;

namespace Billing.Worker.Tests.Support;

internal sealed class StoppableLifetime : IHostApplicationLifetime, IDisposable
{
    private readonly CancellationTokenSource _stopping = new();

    public CancellationToken ApplicationStarted => CancellationToken.None;

    public CancellationToken ApplicationStopping => _stopping.Token;

    public CancellationToken ApplicationStopped => CancellationToken.None;

    public void Dispose() =>
        _stopping.Dispose();

    public void StopApplication() =>
        _stopping.Cancel();
}
