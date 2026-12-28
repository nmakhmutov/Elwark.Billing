using Billing.Application;
using Billing.Application.Providers;
using Billing.Application.Providers.SetProvider;
using Billing.Domain.Extensions;
using DomainCurrency = Billing.Domain.Currency;

namespace Elwark.Contracts.Billing.Admin.V1;

public sealed partial class Provider
{
    internal SetProviderCommand ToCommand(WriteOperator writeOperator) =>
        new(V1.ProviderId.ToDomain(ProviderId), Enabled, Priority.ToPriority(), ToCurrencies(), writeOperator);

    private DomainCurrency[] ToCurrencies()
    {
        if (Currencies.IsEmpty)
            throw "currencies".ToInvalidArgument();

        return
        [
            .. Currencies.Select(value => DomainCurrency.TryParse(value, out var currency)
                ? currency
                : throw "currencies".ToInvalidArgument())
        ];
    }

    internal static Provider From(ProviderDetails provider) =>
        new()
        {
            ProviderId = V1.ProviderId.From(provider.Id),
            Enabled = provider.Enabled,
            Priority = provider.Priority,
            Currencies = { provider.Currencies.Select(currency => currency.Value) }
        };
}
