using Billing.Api.Errors;
using Billing.Api.Grpc;
using Grpc.Core;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;

namespace Billing.Api.Authorization;

internal sealed class GrpcAuthorizationResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _default = new();

    public Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult
    )
    {
        if (authorizeResult.Succeeded || !context.IsGrpcEndpoint)
            return _default.HandleAsync(next, context, policy, authorizeResult);

        return context.WriteGrpcFailure(
            authorizeResult.Challenged ? StatusCode.Unauthenticated : StatusCode.PermissionDenied
        );
    }
}
