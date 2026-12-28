using Billing.Api.Authorization;
using Billing.Api.Errors;
using Billing.Application;
using Billing.Domain.Extensions;
using Elwark.Contracts.Billing.Admin.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Mediator;
using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Grpc.Services;

internal sealed class OperationsGrpcService(ISender sender, TimeProvider clock) : OperationsService.OperationsServiceBase
{
    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListOffersResponse> ListOffers(ListOffersRequest request, ServerCallContext context)
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListOffersResponse.From(result.ValueOrThrow(context), query.Page);
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListPricesResponse> ListPrices(ListPricesRequest request, ServerCallContext context)
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListPricesResponse.From(result.ValueOrThrow(context), query.Page);
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListProvidersResponse> ListProviders(
        ListProvidersRequest request,
        ServerCallContext context
    )
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListProvidersResponse.From(result.ValueOrThrow(context), query.Page);
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListOrdersResponse> ListOrders(ListOrdersRequest request, ServerCallContext context)
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListOrdersResponse.From(result.ValueOrThrow(context));
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<GetOrderResponse> GetOrder(GetOrderRequest request, ServerCallContext context)
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return GetOrderResponse.From(result.ValueOrThrow(context));
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListPaymentEventsResponse> ListPaymentEvents(
        ListPaymentEventsRequest request,
        ServerCallContext context
    )
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListPaymentEventsResponse.From(result.ValueOrThrow(context), query.OrderId, query.Page);
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListReviewEventsResponse> ListReviewEvents(
        ListReviewEventsRequest request,
        ServerCallContext context
    )
    {
        var query = request.ToQuery();
        var result = await sender.Send(query, context.CancellationToken);

        return ListReviewEventsResponse.From(result.ValueOrThrow(context));
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> RetryReviewEvent(RetryReviewEventRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> SetOffer(SetOfferRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> DeleteOffer(DeleteOfferRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> SetPrice(SetPriceRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> DeletePrice(DeletePriceRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> SetProvider(SetProviderRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> RefundOrder(RefundOrderRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.ReadOperations)]
    public override async Task<ListRefundReviewsResponse> ListRefundReviews(
        ListRefundReviewsRequest request,
        ServerCallContext context
    )
    {
        var result = await sender.Send(request.ToQuery(), context.CancellationToken);

        return ListRefundReviewsResponse.From(result.ValueOrThrow(context));
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> RequestRefundCheck(RequestRefundCheckRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    [Authorize(Policy = BillingPolicies.WriteOperations)]
    public override async Task<Empty> ConfirmRefundResult(ConfirmRefundResultRequest request, ServerCallContext context)
    {
        var command = request.ToCommand(GetWriteOperator(context));
        var result = await sender.Send(command, context.CancellationToken);
        result.ValueOrThrow(context);

        return new Empty();
    }

    private WriteOperator GetWriteOperator(ServerCallContext context) =>
        context.GetHttpContext().User.FindWriteOperator(clock.UtcNow)
        ?? throw StatusCode.PermissionDenied.ToRpcException(context);
}
