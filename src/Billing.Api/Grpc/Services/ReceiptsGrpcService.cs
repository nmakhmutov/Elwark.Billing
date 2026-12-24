using Billing.Api.Authorization;
using Billing.Api.Errors;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Mediator;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Grpc.Services;

[Authorize(Policy = BillingPolicies.ReadReceipts)]
internal sealed class ReceiptsGrpcService(ISender sender) : ReceiptsService.ReceiptsServiceBase
{
    public override async Task<ListReceiptsResponse> ListReceipts(
        ListReceiptsRequest request,
        ServerCallContext context
    )
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListReceiptsResponse.From(result.ValueOrThrow(context));
    }

    public override async Task<GetReceiptResponse> GetReceipt(GetReceiptRequest request, ServerCallContext context)
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return GetReceiptResponse.From(result.ValueOrThrow(context));
    }
}
