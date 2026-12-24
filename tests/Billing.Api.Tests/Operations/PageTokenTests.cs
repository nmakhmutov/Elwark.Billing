using Billing.Application;
using Billing.Application.Catalog;
using Billing.Application.Orders;
using Billing.Application.Providers;
using Billing.Domain;
using Elwark.Contracts.Billing.Admin.V1;

namespace Billing.Api.Tests.Operations;

public sealed class PageTokenTests
{
    private const int Limit = 25;

    private static readonly PageWindow Last = new(PageWindow.MaximumOffset - Limit + 1, Limit);
    private static readonly PageWindow BeforeLast = new(PageWindow.MaximumOffset - Limit, Limit);
    private static readonly OrderId Order = new(Guid.CreateVersion7());

    [Fact]
    public void From_OffersBeyondTheMaximumOffset_OmitsTheToken()
    {
        var page = new PagedList<OfferDetails>([], true);

        var response = ListOffersResponse.From(page, Last);

        Assert.False(response.HasNextToken);
    }

    [Fact]
    public void From_PricesBeyondTheMaximumOffset_OmitsTheToken()
    {
        var page = new PagedList<PriceDetails>([], true);

        var response = ListPricesResponse.From(page, Last);

        Assert.False(response.HasNextToken);
    }

    [Fact]
    public void From_ProvidersBeyondTheMaximumOffset_OmitsTheToken()
    {
        var page = new PagedList<ProviderDetails>([], true);

        var response = ListProvidersResponse.From(page, Last);

        Assert.False(response.HasNextToken);
    }

    [Fact]
    public void From_EventsBeyondTheMaximumOffset_OmitsTheToken()
    {
        var page = new PagedList<PaymentEventDetails>([], true);

        var response = ListPaymentEventsResponse.From(page, Order, Last);

        Assert.False(response.HasNextToken);
    }

    [Fact]
    public void From_OffersUpToTheMaximumOffset_IssuesAnAcceptedToken()
    {
        var page = new PagedList<OfferDetails>([], true);

        var response = ListOffersResponse.From(page, BeforeLast);

        var next = new Elwark.Contracts.Common.V1.PageRequest { Token = response.NextToken };
        Assert.Equal(PageWindow.MaximumOffset, Elwark.Contracts.Common.V1.PageRequest.ToDomain(next).Offset);
    }
}
