using Billing.Api.Security;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Tests.Security;

[Authorize(Policy = BillingAuthorization.ReadReceipts)]
internal sealed class ReceiptsProbe : ReceiptsService.ReceiptsServiceBase
{
    public override Task<ListReceiptsResponse> ListReceipts(ListReceiptsRequest request, ServerCallContext context) =>
        Task.FromResult(new ListReceiptsResponse());
}
