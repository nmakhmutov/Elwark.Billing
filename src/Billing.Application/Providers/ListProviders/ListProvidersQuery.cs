using Mediator;

namespace Billing.Application.Providers.ListProviders;

public sealed record ListProvidersQuery(PageWindow Page) : IQuery<Result<PagedList<ProviderDetails>>>;

internal sealed class ListProvidersQueryHandler(IProviderReader providers)
    : IQueryHandler<ListProvidersQuery, Result<PagedList<ProviderDetails>>>
{
    public async ValueTask<Result<PagedList<ProviderDetails>>> Handle(
        ListProvidersQuery query,
        CancellationToken cancellationToken
    )
    {
        var items = await providers.ListAsync(query.Page.Offset, query.Page.Limit + 1, cancellationToken);

        return new Success<PagedList<ProviderDetails>>(PagedList<ProviderDetails>.From(items, query.Page.Limit));
    }
}
