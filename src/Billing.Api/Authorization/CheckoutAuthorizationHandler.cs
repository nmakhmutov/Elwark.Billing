using Billing.Api.Configuration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Billing.Api.Authorization;

internal sealed class CheckoutAuthorizationHandler(IOptions<ProductsOptions> products)
    : AuthorizationHandler<CheckoutRequirement>
{
    protected override Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        CheckoutRequirement requirement
    )
    {
        if (context.User.IsCheckoutCaller(products.Value))
            context.Succeed(requirement);

        return Task.CompletedTask;
    }
}
