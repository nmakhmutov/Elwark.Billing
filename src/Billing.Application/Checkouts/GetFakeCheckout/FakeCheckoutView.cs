using System.Globalization;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Application.Checkouts.GetFakeCheckout;

public sealed record FakeCheckoutView(
    SkuId Sku,
    Money Price,
    CheckoutStatus Status,
    bool CanPay,
    bool IsDeclined,
    bool IsReversed,
    string ReturnOrigin
)
{
    public string DisplayPrice
    {
        get
        {
            var amount = Price.MajorUnits.ToString($"F{Price.Currency.MinorUnitDigits}", CultureInfo.InvariantCulture);

            return $"{amount} {Price.Currency}";
        }
    }

    public bool IsOpen => Status == CheckoutStatus.Completed || CanPay;

    public bool CanRefund => Status == CheckoutStatus.Completed && !IsReversed;

    public static FakeCheckoutView From(StoredCheckout stored, bool reversed, DateTimeOffset now)
    {
        var state = new CheckoutState(stored.Status, stored.Url, stored.ExpiresAt, now);
        var declined = state.Status == CheckoutStatus.Failed && stored.DeclinedAt is not null;
        var payable = !reversed
            && stored.Url is not null
            && stored.SupersededAt is null
            && now < stored.ExpiresAt
            && (state.Status == CheckoutStatus.Pending || declined);

        return new FakeCheckoutView(
            stored.Sku,
            stored.Price,
            state.Status,
            payable,
            declined,
            reversed,
            stored.ReturnUrl.Origin
        );
    }
}
