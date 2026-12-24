using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal sealed class FixedOptionsMonitor<TOptions>(TOptions value) : IOptionsMonitor<TOptions>
{
    public TOptions CurrentValue =>
        value;

    public TOptions Get(string? name) =>
        value;

    public IDisposable? OnChange(Action<TOptions, string?> listener) =>
        null;
}
