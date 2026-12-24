using Billing.Api.Authorization;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Integration.Tests.Support;

internal sealed class ReceiptsProbe(ProbeBehavior behavior) : ReceiptsService.ReceiptsServiceBase
{
    [Authorize(Policy = BillingPolicies.ReadReceipts)]
    public override async Task<ListReceiptsResponse> ListReceipts(
        ListReceiptsRequest request,
        ServerCallContext context
    )
    {
        await behavior.Invoke(context);

        return new ListReceiptsResponse();
    }

    [Authorize(Policy = BillingPolicies.Maintenance)]
    public override Task<GetReceiptResponse> GetReceipt(GetReceiptRequest request, ServerCallContext context) =>
        Task.FromResult(new GetReceiptResponse());
}
