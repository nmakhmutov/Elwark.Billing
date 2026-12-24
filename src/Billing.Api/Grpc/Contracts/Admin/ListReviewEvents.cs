using Billing.Application;
using Billing.Application.Payments;
using Billing.Application.Payments.ListReviewEvents;
using Elwark.Contracts.Common.V1;
using DomainEventId = Billing.Domain.EventId;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListReviewEventsRequest
{
    internal ListReviewEventsQuery ToQuery() =>
        new(ToReason(), ToCursor(), PageRequest.ToLimit(Page));

    private ReviewReason? ToReason()
    {
        if (!HasReason)
            return null;

        return ToDomain(Reason) ?? throw "reason".ToInvalidArgument();
    }

    private DomainEventId? ToCursor() =>
        PageRequest.ToCursor(Page) is { } id ? new DomainEventId(id) : null;

    internal static ReviewReason? ToDomain(PaymentReviewReason reason) =>
        reason switch
        {
            PaymentReviewReason.UnknownCheckout => ReviewReason.UnknownCheckout,
            PaymentReviewReason.StaleAttempt => ReviewReason.StaleAttempt,
            PaymentReviewReason.SecondPayment => ReviewReason.SecondPayment,
            PaymentReviewReason.QuoteMismatch => ReviewReason.QuoteMismatch,
            PaymentReviewReason.ProviderOrderConflict => ReviewReason.ProviderOrderConflict,
            PaymentReviewReason.PaymentNotReceived => ReviewReason.PaymentNotReceived,
            PaymentReviewReason.RetriesExhausted => ReviewReason.RetriesExhausted,
            PaymentReviewReason.Unreadable => ReviewReason.Unreadable,
            _ => null
        };
}

public sealed partial class ListReviewEventsResponse
{
    internal static ListReviewEventsResponse From(PagedList<ReviewEventDetails> page)
    {
        var response = new ListReviewEventsResponse
        {
            Events = { page.Items.Select(ReviewEvent.From) }
        };
        if (page.HasMore && page.Items[^1].Id is { } last)
            response.NextToken = PageRequest.NextTokenAfter(last.Value);

        return response;
    }
}
