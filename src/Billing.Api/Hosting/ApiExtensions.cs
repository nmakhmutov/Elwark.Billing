using Billing.Api.Authentication;
using Billing.Api.Authorization;
using Billing.Api.Errors;
using Billing.Api.Grpc;
using Billing.Api.Grpc.Services;
using Billing.Api.Pages;
using Billing.Application;
using Billing.Infrastructure;

namespace Billing.Api.Hosting;

internal static class ApiExtensions
{
    extension(WebApplicationBuilder builder)
    {
        internal void AddBillingApi()
        {
            builder.AddLogging();
            builder.AddNetwork();
            builder.Services.AddProblems();
            builder.Services.AddIngress();
            builder.Services.AddRequestBudgets();
            builder.Services.AddRequestLimits();
            builder.Services.AddRequestRateLimits();
            builder.Services.AddBillingApplication();
            builder.AddBillingInfrastructure();
            builder.Services.AddGrpcHosting();
            builder.Services.AddTokenAuthentication();
            builder.Services.AddBillingAuthorization();
            builder.Services.AddBillingPages();
        }
    }

    extension(WebApplication app)
    {
        internal void UseBillingApi()
        {
            app.UseMiddleware<RequestCompletionMiddleware>();
            app.UseProblems();
            app.UseNetwork();
            app.UseIngress();
            app.UseMiddleware<ProbeLimitMiddleware>();
            app.UseRouting();
            app.UseMiddleware<GrpcPortMiddleware>();
            app.UseRequestTimeouts();
            app.UseMiddleware<RequestLimitMiddleware>();
            app.UseAuthentication();
            app.UseAuthorization();
            app.UseRateLimiter();
        }

        internal void MapBillingEndpoints()
        {
            app.MapHealth();
            app.MapGrpcService<CheckoutGrpcService>()
                .RequireRateLimiting(RateLimitPolicies.Grpc);
            app.MapRazorPages();
            app.MapGrpcService<BillingMaintenanceGrpcService>()
                .RequireRateLimiting(RateLimitPolicies.Grpc)
                .WithRequestTimeout(RequestTimeoutPolicies.Maintenance);
        }
    }
}
