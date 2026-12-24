using Billing.Api.Authorization;
using Billing.Api.Errors;
using Billing.Application.Delivery.DeliverBillingEvents;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Application.Payments.ProcessProviderEvents;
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
    public override async Task<DeliverBillingEventsResponse> DeliverBillingEvents(
        Empty request,
        ServerCallContext context
    )
    {
        var result = await sender.Send(new DeliverBillingEventsCommand(), context.CancellationToken);

        return result.Match(
            DeliverBillingEventsResponse.From,
            failure => throw failure.ToRpcException(context)
        );
    }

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

    public override async Task<ProcessProviderEventsResponse> ProcessProviderEvents(
        Empty request,
        ServerCallContext context
    )
    {
        var result = await sender.Send(new ProcessProviderEventsCommand(), context.CancellationToken);

        return result.Match(
            ProcessProviderEventsResponse.From,
            failure => throw failure.ToRpcException(context)
        );
    }
}
