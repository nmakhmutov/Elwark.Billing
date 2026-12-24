using Billing.Api.Authorization;
using Billing.Api.Configuration;
using Billing.Api.Errors;
using Billing.Api.Hosting;
using Billing.Application;
using Elwark.Contracts.Billing.V1;
using Grpc.Core;
using Mediator;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.Extensions.Options;

namespace Billing.Api.Grpc.Services;

[Authorize(Policy = BillingPolicies.Checkout)]
internal sealed class CheckoutGrpcService(ISender sender, IOptions<ProductsOptions> products)
    : CheckoutService.CheckoutServiceBase
{
    [RequestTimeout(RequestTimeoutPolicies.Checkout)]
    public override async Task<ListOffersResponse> ListOffers(ListOffersRequest request, ServerCallContext context)
    {
        var query = request.ToQuery(Caller(context));
        var result = await sender.Send(query, context.CancellationToken);

        return ListOffersResponse.From(result.ValueOrThrow(context), query.Page);
    }

    [RequestTimeout(RequestTimeoutPolicies.Checkout)]
    public override async Task<CreateCheckoutResponse> CreateCheckout(
        CreateCheckoutRequest request,
        ServerCallContext context
    )
    {
        var command = request.ToCommand(Caller(context));
        var result = await sender.Send(command, context.CancellationToken);

        return CreateCheckoutResponse.From(result.ValueOrThrow(context));
    }

    [RequestTimeout(RequestTimeoutPolicies.Checkout)]
    public override async Task<GetCheckoutResponse> GetCheckout(
        GetCheckoutRequest request,
        ServerCallContext context
    )
    {
        var query = request.ToQuery(Caller(context));
        var result = await sender.Send(query, context.CancellationToken);

        return GetCheckoutResponse.From(result.ValueOrThrow(context));
    }

    private ProductClient Caller(ServerCallContext context) =>
        context.GetHttpContext().User.FindProduct(products.Value)
        ?? throw StatusCode.PermissionDenied.ToRpcException(context);
}
