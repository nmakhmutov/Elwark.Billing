using Billing.Application.Payments.RefundChecks;
using Billing.Domain.Extensions;
using Mediator;

namespace Billing.Application.Payments.ListRefundReviews;

public sealed record ListRefundReviewsQuery(RefundReviewCursor? After, int Limit)
    : IQuery<Result<PagedList<RefundReviewItem>>>;

internal sealed class ListRefundReviewsQueryHandler(IRefundReviewReader reviews, TimeProvider clock)
    : IQueryHandler<ListRefundReviewsQuery, Result<PagedList<RefundReviewItem>>>
{
    public async ValueTask<Result<PagedList<RefundReviewItem>>> Handle(
        ListRefundReviewsQuery query,
        CancellationToken cancellationToken
    )
    {
        var items = await reviews.ListAsync(clock.UtcNow, query.Limit + 1, cancellationToken, query.After);

        return new Success<PagedList<RefundReviewItem>>(PagedList<RefundReviewItem>.From(items, query.Limit));
    }
}
