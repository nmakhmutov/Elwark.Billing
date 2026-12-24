using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal sealed class ReceiptsAuthorizationHandler : AuthorizationHandler<ReceiptsRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        ReceiptsRequirement requirement
    )
    {
        if (context.User.IsReceiptsCaller())
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
