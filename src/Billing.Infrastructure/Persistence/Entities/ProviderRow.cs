using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class ProviderRow
{
    public ProviderId Id { get; private set; }

    public bool Enabled { get; private set; }

    public int Priority { get; private set; }

    public string[] Currencies { get; private set; } = null!;

    public string? SecretReference { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public uint Version { get; private set; }
}
