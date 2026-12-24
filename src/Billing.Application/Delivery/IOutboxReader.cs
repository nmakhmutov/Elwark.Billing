namespace Billing.Application.Delivery;

public interface IOutboxReader
{
    Task<IReadOnlyList<OutboxBacklog>> ReadBacklogAsync(CancellationToken cancellationToken);
}
