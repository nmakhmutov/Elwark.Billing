using Microsoft.AspNetCore.Authorization;

namespace Billing.Api.Authorization;

internal static class AuthorizationRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddBillingAuthorization()
        {
            services.AddSingleton<IAuthorizationHandler, ReceiptsAuthorizationHandler>();
            services.AddSingleton<IAuthorizationHandler, OperatorAuthorizationHandler>();
            services.AddSingleton<IAuthorizationHandler, MaintenanceAuthorizationHandler>();
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, GrpcAuthorizationResultHandler>();
            var deny = new AuthorizationPolicyBuilder()
                .RequireAssertion(context => context.Resource is HttpContext http && http.GetEndpoint() is null)
                .Build();
            services.AddAuthorizationBuilder()
                .SetDefaultPolicy(deny)
                .SetFallbackPolicy(deny)
                .AddPolicy(BillingPolicies.ReadReceipts, policy => policy
                    .RequireAuthenticatedUser()
                    .AddRequirements(new ReceiptsRequirement()))
                .AddPolicy(BillingPolicies.ReadOperations, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole(BillingPolicies.AdminRole, BillingPolicies.ViewerRole)
                    .AddRequirements(new OperatorRequirement(BillingPolicies.ReadOperations)))
                .AddPolicy(BillingPolicies.WriteOperations, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole(BillingPolicies.AdminRole)
                    .AddRequirements(new OperatorRequirement(BillingPolicies.WriteOperations)))
                .AddPolicy(BillingPolicies.Maintenance, policy => policy
                    .RequireAuthenticatedUser()
                    .AddRequirements(new MaintenanceRequirement()));
        }
    }
}
