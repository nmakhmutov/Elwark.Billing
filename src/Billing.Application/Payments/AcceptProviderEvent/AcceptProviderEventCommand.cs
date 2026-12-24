using Billing.Domain;
using Mediator;

namespace Billing.Application.Payments.AcceptProviderEvent;

public sealed record AcceptProviderEventCommand(ProviderId ProviderId, PaymentNotification Notification)
    : ICommand<Result<Unit>>;

internal sealed class AcceptProviderEventCommandHandler(ProviderEventProcessor processor)
    : ICommandHandler<AcceptProviderEventCommand, Result<Unit>>
{
    public async ValueTask<Result<Unit>> Handle(
        AcceptProviderEventCommand command,
        CancellationToken cancellationToken
    )
    {
        var accepted = await processor.AcceptAsync(command.ProviderId, command.Notification, cancellationToken);

        return accepted;
    }
}
