using Billing.Application;
using Billing.Application.Catalog;
using Billing.Application.Catalog.SetPrice;
using Elwark.Contracts.Billing.V1;
using Google.Protobuf.WellKnownTypes;
using DomainCountry = Billing.Domain.Country;
using DomainCurrency = Billing.Domain.Currency;
using DomainMoney = Billing.Domain.Money;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class OfferPrice
{
    internal SetPriceCommand ToCommand(WriteOperator writeOperator) =>
        new(
            V1.PriceId.ToDomain(PriceId),
            Billing.V1.SkuId.ToDomain(Sku),
            ToMoney(),
            ToCountry(),
            Active,
            [.. Bindings.Select(binding => binding.ToDomain())],
            UpdatedAt.ToUpdatedAt(),
            writeOperator
        );

    private DomainMoney ToMoney()
    {
        if (AmountMinor <= 0)
            throw "amount_minor".ToInvalidArgument();

        return DomainCurrency.TryParse(Currency, out var currency)
            ? new DomainMoney(AmountMinor, currency)
            : throw "currency".ToInvalidArgument();
    }

    private DomainCountry? ToCountry()
    {
        if (!HasCountry)
            return null;

        return DomainCountry.TryParse(Country, out var country)
            ? country
            : throw "country".ToInvalidArgument();
    }

    internal static OfferPrice From(PriceDetails price)
    {
        var message = new OfferPrice
        {
            PriceId = V1.PriceId.From(price.Id),
            Sku = SkuId.From(price.Sku),
            AmountMinor = price.Price.MinorUnits,
            Currency = price.Price.Currency.Value,
            Active = price.Active,
            UpdatedAt = Timestamp.FromDateTimeOffset(price.UpdatedAt),
            Bindings = { price.Routes.Select(ProviderBinding.From) }
        };
        if (price.Country is { } country)
            message.Country = country.Value;

        return message;
    }
}
