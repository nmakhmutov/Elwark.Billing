using Billing.Domain;
using Billing.Domain.Extensions;
using Billing.Domain.PaymentProviders;
using Mediator;

namespace Billing.Application.Providers.SetProvider;

public sealed record SetProviderCommand(
    ProviderId ProviderId,
    bool Enabled,
    int Priority,
    IReadOnlyList<Currency> Currencies
) : ICommand<Result<Unit>>;

internal sealed class SetProviderCommandHandler(
    IPaymentProviderRepository providers,
    IEnumerable<IPaymentProvider> adapters,
    IUnitOfWork unitOfWork,
    TimeProvider clock
) : ChangeCommandHandler<SetProviderCommand>(unitOfWork)
{
    protected override async Task<TransactionStep<Result<Unit>>> ApplyAsync(
        SetProviderCommand command,
        CancellationToken cancellationToken
    )
    {
        var provider = await providers.LoadForUpdateAsync(command.ProviderId, cancellationToken);
        var needsAdapter = provider is null || command.Enabled;
        if (needsAdapter && !adapters.Any(adapter => adapter.Id == command.ProviderId))
            return Refused(new Failure.ProviderAdapterMissing());

        var now = clock.UtcNow;
        if (provider is null)
        {
            provider = PaymentProvider.Register(command.ProviderId, command.Priority, command.Currencies, now);
            providers.Add(provider);
        }

        provider.Configure(command.Enabled, command.Priority, command.Currencies, now);

        return Applied();
    }
}
