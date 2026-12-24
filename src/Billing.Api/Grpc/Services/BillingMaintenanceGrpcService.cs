using Billing.Api.Authorization;
using Billing.Api.Errors;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Elwark.Contracts.Billing.Maintenance.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Mediator;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Grpc.Services;

[Authorize(Policy = BillingPolicies.Maintenance)]
internal sealed class BillingMaintenanceGrpcService(ISender sender)
    : BillingMaintenanceService.BillingMaintenanceServiceBase
{
    public override async Task<ClearExpiredCheckoutUrlsResponse> ClearExpiredCheckoutUrls(
        Empty request,
        ServerCallContext context
    )
    {
        var result = await sender.Send(new ClearExpiredCheckoutUrlsCommand(), context.CancellationToken);

        return result.Match(
            ClearExpiredCheckoutUrlsResponse.From,
            failure => throw failure.ToRpcException(context)
        );
    }
}
