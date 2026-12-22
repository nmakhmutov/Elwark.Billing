using Billing.Api.Security;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Tests.Security;

internal sealed class OperationsProbe : OperationsService.OperationsServiceBase
{
    public override Task<GetOrderResponse> GetOrder(GetOrderRequest request, ServerCallContext context) =>
        Task.FromResult(new GetOrderResponse());

    [Authorize(Policy = BillingAuthorization.ReadOperations)]
    public override Task<ListOrdersResponse> ListOrders(ListOrdersRequest request, ServerCallContext context) =>
        Task.FromResult(new ListOrdersResponse());

    [Authorize(Policy = BillingAuthorization.WriteOperations)]
    public override Task<Empty> RefundOrder(RefundOrderRequest request, ServerCallContext context) =>
        Task.FromResult(new Empty());
}
