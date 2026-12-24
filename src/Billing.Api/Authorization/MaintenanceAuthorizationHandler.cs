using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal sealed class MaintenanceAuthorizationHandler : AuthorizationHandler<MaintenanceRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        MaintenanceRequirement requirement
    )
    {
        if (context.User.IsMaintenanceCaller())
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
