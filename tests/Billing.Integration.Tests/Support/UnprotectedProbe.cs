using Elwark.Contracts.Billing.Events.V1;
using Grpc.Core;

namespace Billing.Integration.Tests.Support;

internal sealed class UnprotectedProbe : BillingEventsService.BillingEventsServiceBase
{
    public override Task<HandleBillingEventResponse> HandleBillingEvent(
        HandleBillingEventRequest request,
        ServerCallContext context
    ) =>
        Task.FromResult(new HandleBillingEventResponse());
}
