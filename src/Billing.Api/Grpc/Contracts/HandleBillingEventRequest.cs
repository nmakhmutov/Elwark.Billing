using Billing.Application.Delivery;
using Elwark.Contracts.Billing.V1;
using Google.Protobuf.WellKnownTypes;
using DomainReversalReason = Billing.Domain.Orders.ReversalReason;

namespace Elwark.Contracts.Billing.Events.V1;

public sealed partial class HandleBillingEventRequest
{
    internal static HandleBillingEventRequest From(BillingEvent billingEvent) =>
        billingEvent switch
        {
            BillingEvent.PurchaseCompleted completed => new HandleBillingEventRequest
            {
                Completed = new PurchaseCompleted
                {
                    EventId = Common.V1.EventId.From(completed.Id),
                    OrderId = OrderId.From(completed.OrderId),
                    AccountId = Common.V1.AccountId.From(completed.AccountId),
                    Sku = SkuId.From(completed.Sku),
                    Attributes =
                    {
                        completed.Attributes.Select(item =>
                            new Billing.V1.Attribute { Key = item.Key, Value = item.Value }
                        )
                    },
                    AmountMinor = completed.Price.MinorUnits,
                    Currency = completed.Price.Currency.Value,
                    OccurredAt = Timestamp.FromDateTimeOffset(completed.OccurredAt)
                }
            },
            BillingEvent.PurchaseReversed reversed => new HandleBillingEventRequest
            {
                Reversed = new PurchaseReversed
                {
                    EventId = Common.V1.EventId.From(reversed.Id),
                    OrderId = OrderId.From(reversed.OrderId),
                    Reason = reversed.Reason switch
                    {
                        DomainReversalReason.Refund => ReversalReason.Refund,
                        DomainReversalReason.Chargeback => ReversalReason.Chargeback,
                        _ => throw new ArgumentException("The reversal reason is unspecified.", nameof(billingEvent))
                    },
                    OccurredAt = Timestamp.FromDateTimeOffset(reversed.OccurredAt)
                }
            }
        };
}
