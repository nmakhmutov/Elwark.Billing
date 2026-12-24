using Billing.Domain;
using Mediator;

namespace Billing.Application.Payments.ListReviewEvents;

public sealed record ListReviewEventsQuery(ReviewReason? Reason, EventId? After, int Limit)
    : IQuery<Result<PagedList<ReviewEventDetails>>>;

internal sealed class ListReviewEventsQueryHandler(IReviewEventReader events)
    : IQueryHandler<ListReviewEventsQuery, Result<PagedList<ReviewEventDetails>>>
{
    public async ValueTask<Result<PagedList<ReviewEventDetails>>> Handle(
        ListReviewEventsQuery query,
        CancellationToken cancellationToken
    )
    {
        var items = await events.ListAsync(query.Reason, query.After, query.Limit + 1, cancellationToken);

        return new Success<PagedList<ReviewEventDetails>>(PagedList<ReviewEventDetails>.From(items, query.Limit));
    }
}
