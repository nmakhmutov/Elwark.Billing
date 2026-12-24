using Billing.Application;
using Billing.Application.Providers;
using Billing.Application.Providers.ListProviders;
using Elwark.Contracts.Common.V1;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class ListProvidersRequest
{
    internal ListProvidersQuery ToQuery() =>
        new(PageRequest.ToDomain(Page));
}

public sealed partial class ListProvidersResponse
{
    internal static ListProvidersResponse From(PagedList<ProviderDetails> page, PageWindow window)
    {
        var response = new ListProvidersResponse
        {
            Providers = { page.Items.Select(Provider.From) }
        };
        if (page.HasMore && PageRequest.NextTokenAfter(window) is { } token)
            response.NextToken = token;

        return response;
    }
}
