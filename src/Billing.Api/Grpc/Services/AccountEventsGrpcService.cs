using Billing.Api.Authorization;
using Billing.Api.Errors;
using Elwark.Contracts;
using Elwark.Contracts.Identity.Events.V1;
using Grpc.Core;
using Mediator;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Grpc.Services;

[Authorize(Policy = BillingPolicies.AccountEvents)]
internal sealed class AccountEventsGrpcService(ISender sender)
    : AccountEventsReceiverService.AccountEventsReceiverServiceBase
{
    public override async Task<DeliverAccountEventResponse> DeliverAccountEvent(
        DeliverAccountEventRequest request,
        ServerCallContext context
    )
    {
        var deleted = request.Deleted ?? throw "body".ToInvalidArgument();
        var command = deleted.ToCommand();
        var result = await sender.Send(command, context.CancellationToken);
        var applied = result.ValueOrThrow(context);

        return new DeliverAccountEventResponse
        {
            EventId = deleted.EventId,
            Outcome = applied ? DeliveryAckOutcome.Applied : DeliveryAckOutcome.AlreadyApplied
        };
    }
}
