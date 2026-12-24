using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Extensions;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed record ReviewEventRecord(
    Guid Id,
    string ProviderId,
    int Kind,
    int? ReviewReason,
    string ProviderOrderId,
    Guid? CheckoutId,
    Guid? OrderId,
    long AmountMinor,
    string Currency,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? ProcessedAt
)
{
    public ReviewEventDetails ToDetails() =>
        new(
            Id != Guid.Empty ? new EventId(Id) : null,
            ProviderId.IsNotEmpty ? new ProviderId(ProviderId) : null,
            (ProviderEventKind)Kind,
            (ReviewReason?)ReviewReason,
            Billing.Domain.ProviderOrderId.TryParse(ProviderOrderId, out var order) ? order : null,
            CheckoutId is { } checkout && checkout != Guid.Empty ? new CheckoutId(checkout) : null,
            OrderId is { } opened && opened != Guid.Empty ? new OrderId(opened) : null,
            AmountMinor > 0 ? AmountMinor : null,
            Billing.Domain.Currency.TryParse(Currency, out var currency) ? currency : null,
            ReceivedAt,
            ProcessedAt
        );
}
