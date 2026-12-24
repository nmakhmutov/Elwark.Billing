using Billing.Application;
using Billing.Application.Checkouts.CreateCheckout;
using Billing.Domain;
using Elwark.Contracts.Common.V1;
using DomainCountry = Billing.Domain.Country;
using DomainIdempotencyKey = Billing.Domain.Checkouts.IdempotencyKey;
using DomainReturnUrl = Billing.Domain.Checkouts.ReturnUrl;

namespace Elwark.Contracts.Billing.V1;

public sealed partial class CreateCheckoutRequest
{
    internal CreateCheckoutCommand ToCommand(ProductClient caller) =>
        new(
            caller,
            Common.V1.AccountId.ToDomain(AccountId),
            SkuId.ToDomain(Sku),
            DomainIdempotencyKey.TryParse(IdempotencyKey, out var key)
                ? key
                : throw "idempotency_key".ToInvalidArgument(),
            ToReturnUrl(),
            ToCountry()
        );

    private DomainCountry? ToCountry()
    {
        if (!HasCountry)
            return null;

        return DomainCountry.TryParse(Country, out var country)
            ? country
            : throw "country".ToInvalidArgument();
    }

    private DomainReturnUrl ToReturnUrl()
    {
        if (DomainReturnUrl.TryParse(ReturnUrl, out var url))
            return url;

        throw "return_url".ToInvalidArgument(
            WebAddress.NeedsPunycode(ReturnUrl)
                ? InvalidWireValueException.PunycodeRequired
                : InvalidWireValueException.Invalid
        );
    }
}
