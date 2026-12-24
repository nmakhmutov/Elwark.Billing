using Billing.Api.Authorization;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Integration.Tests.Support;

[Authorize(Policy = BillingPolicies.ReadReceipts)]
internal sealed class ReceiptsProbe(ProbeBehavior behavior) : ReceiptsService.ReceiptsServiceBase
{
    public override async Task<ListReceiptsResponse> ListReceipts(
        ListReceiptsRequest request,
        ServerCallContext context
    )
    {
        await behavior.Invoke(context);

        return new ListReceiptsResponse();
    }
}
