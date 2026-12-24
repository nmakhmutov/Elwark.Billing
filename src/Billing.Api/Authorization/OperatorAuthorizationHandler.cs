using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal sealed class OperatorAuthorizationHandler : AuthorizationHandler<OperatorRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        OperatorRequirement requirement
    )
    {
        if (context.User.IsOperator(requirement.Scope))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
