using Billing.Application.Orders;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;
using Elwark.Contracts.Billing.Admin.V1;
using WireOrder = Elwark.Contracts.Billing.Admin.V1.Order;

namespace Billing.Api.Tests.Operations;

public sealed class OrderWireTests
{
    private static readonly OrderId Id = new(Guid.CreateVersion7());

    [Theory]
    [InlineData(OrderStatus.Pending, "pending")]
    [InlineData(OrderStatus.Paid, "paid")]
    [InlineData(OrderStatus.Declined, "declined")]
    [InlineData(OrderStatus.Reversed, "reversed")]
    public void From_OrderStatus_ReturnsLowerCaseStatus(OrderStatus status, string expected)
    {
        var details = Details(status);

        var order = WireOrder.From(details);

        Assert.Equal(expected, order.Status);
    }

    [Theory]
    [InlineData((int)ProviderEventStatus.Pending, "pending")]
    [InlineData((int)ProviderEventStatus.Processed, "processed")]
    [InlineData((int)ProviderEventStatus.Held, "held")]
    [InlineData((int)ProviderEventStatus.Review, "review")]
    public void From_EventStatus_ReturnsLowerCaseStatus(int status, string expected)
    {
        var details = new PaymentEventDetails(EventId.New(), (ProviderEventStatus)status);

        var item = PaymentEvent.From(details, Id);

        Assert.Equal(expected, item.Status);
    }

    [Fact]
    public void ToQuery_IssuedToken_ReturnsTheOrder()
    {
        var token = ListOrdersRequest.NextToken(Id);
        var request = new ListOrdersRequest { Page = new Elwark.Contracts.Common.V1.PageRequest { Token = token } };

        var query = request.ToQuery();

        Assert.Equal(Id, query.After);
    }

    private static OrderDetails Details(OrderStatus status) =>
        new(
            Id,
            new AccountId(42),
            new SkuId("sku"),
            new Money(100, new Currency("EUR")),
            status,
            SkuAttributes.None,
            new Billing.Domain.ProviderId("fake"),
            new ProviderItem("item"),
            new Billing.Domain.PriceId(Guid.CreateVersion7()),
            new ProviderOrderId("order-1")
        );
}
