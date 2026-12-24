using System.Globalization;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts.GetFakeCheckout;

public sealed record FakeCheckoutView(SkuId Sku, Money Price, CheckoutStatus Status, bool Hosted)
{
    public string DisplayPrice
    {
        get
        {
            var amount = Price.MajorUnits.ToString($"F{Price.Currency.MinorUnitDigits}", CultureInfo.InvariantCulture);

            return $"{amount} {Price.Currency}";
        }
    }

    public bool IsOpen => Status == CheckoutStatus.Completed || Status == CheckoutStatus.Pending && Hosted;

    public bool CanPay => Status == CheckoutStatus.Pending && Hosted;

    public bool CanRefund => Status == CheckoutStatus.Completed;
}
