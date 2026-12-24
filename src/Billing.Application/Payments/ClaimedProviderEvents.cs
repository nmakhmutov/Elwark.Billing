using Billing.Domain;

namespace Billing.Application.Payments;

public sealed record ClaimedProviderEvents(
    IReadOnlyList<ClaimedProviderEvent> Readable,
    IReadOnlyList<EventId> Unreadable
)
{
    public int Count => Readable.Count + Unreadable.Count;
}
