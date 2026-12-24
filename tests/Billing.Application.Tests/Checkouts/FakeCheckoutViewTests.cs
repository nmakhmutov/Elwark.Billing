using Billing.Application.Checkouts.GetFakeCheckout;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Tests.Checkouts;

public sealed class FakeCheckoutViewTests
{
    [Theory]
    [InlineData(4900, "EUR", "49.00 EUR")]
    [InlineData(5, "EUR", "0.05 EUR")]
    [InlineData(4900, "JPY", "4900 JPY")]
    [InlineData(4900, "KWD", "4.900 KWD")]
    public void DisplayPrice_CurrencyMinorUnits_ShowsMajorUnits(long minorUnits, string currency, string expected)
    {
        var price = new Money(minorUnits, new Currency(currency));
        var view = new FakeCheckoutView(
            new SkuId("sku"),
            price,
            CheckoutStatus.Pending,
            true,
            false,
            false,
            "https://shop.example"
        );

        var displayed = view.DisplayPrice;

        Assert.Equal(expected, displayed);
    }
}
