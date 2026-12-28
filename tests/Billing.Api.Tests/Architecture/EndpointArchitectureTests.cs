using Billing.Api.Authorization;
using Billing.Api.Hosting;
using Billing.Api.Tests.Support;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http.Timeouts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Billing.Api.Tests.Architecture;

public sealed class EndpointArchitectureTests
{
    private const string ClearExpiredCheckoutUrlsRoute =
        "/elwark.billing.maintenance.v1.BillingMaintenanceService/ClearExpiredCheckoutUrls";

    [Theory]
    [InlineData(HealthEndpoints.LivenessPath)]
    [InlineData(HealthEndpoints.ReadinessPath)]
    public async Task MapBillingEndpoints_HealthProbe_IsAnonymousAndShortCircuits(string path)
    {
        await using var app = WebApplication.BuildBillingApi();

        var endpoint = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText == path
        );

        Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.NotNull(endpoint.Metadata.GetMetadata<IShortCircuitMetadata>());
    }

    [Fact]
    public async Task MapBillingEndpoints_MaintenanceMethod_UsesTheMaintenanceTimeout()
    {
        await using var app = WebApplication.BuildBillingApi();
        var timeouts = app.Services.GetRequiredService<IOptions<RequestTimeoutOptions>>().Value;

        var endpoint = Assert.Single(
            ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText == ClearExpiredCheckoutUrlsRoute
        );

        var policy = endpoint.Metadata.GetMetadata<RequestTimeoutAttribute>()?.PolicyName;
        Assert.Equal(RequestTimeoutPolicies.Maintenance, policy);
        Assert.Equal(TimeSpan.FromMinutes(2), timeouts.Policies[RequestTimeoutPolicies.Maintenance].Timeout);
    }

    [Fact]
    public async Task MapBillingEndpoints_NonAnonymousEndpoint_NamesBillingPolicy()
    {
        await using var app = WebApplication.BuildBillingApi();

        var violations = app.MappedEndpoints.WithoutNamedPolicy;

        Assert.Empty(violations);
    }

    [Fact]
    public async Task MapBillingEndpoints_GrpcEndpoint_HasRateLimitPolicy()
    {
        await using var app = WebApplication.BuildBillingApi();

        var violations = app.MappedEndpoints.GrpcWithoutRateLimit;

        Assert.Empty(violations);
    }

    [Fact]
    public async Task WithoutNamedPolicy_CompliantService_ReportsNothing()
    {
        await using var app = WebApplication.BuildBillingApi();
        app.MapGrpcService<CompliantService>().RequireRateLimiting(RateLimitPolicies.Grpc);

        var violations = app.MappedEndpoints.WithoutNamedPolicy;

        Assert.Empty(violations);
    }

    [Fact]
    public async Task WithoutNamedPolicy_RoleOnlyService_ReportsItsMethods()
    {
        await using var app = WebApplication.BuildBillingApi();
        app.MapGrpcService<RoleOnlyService>();

        var violations = app.MappedEndpoints.WithoutNamedPolicy;

        Assert.NotEmpty(violations);
    }

    [Fact]
    public async Task GrpcWithoutRateLimit_CompliantService_ReportsNothing()
    {
        await using var app = WebApplication.BuildBillingApi();
        app.MapGrpcService<CompliantService>().RequireRateLimiting(RateLimitPolicies.Grpc);

        var violations = app.MappedEndpoints.GrpcWithoutRateLimit;

        Assert.Empty(violations);
    }

    [Fact]
    public async Task GrpcWithoutRateLimit_UnlimitedService_ReportsItsMethods()
    {
        await using var app = WebApplication.BuildBillingApi();
        app.MapGrpcService<RoleOnlyService>();

        var violations = app.MappedEndpoints.GrpcWithoutRateLimit;

        Assert.NotEmpty(violations);
    }

    [Theory]
    [InlineData(BillingPolicies.AccountEvents)]
    [InlineData(BillingPolicies.ReadReceipts)]
    [InlineData(BillingPolicies.ReadOperations)]
    [InlineData(BillingPolicies.WriteOperations)]
    [InlineData(BillingPolicies.Maintenance)]
    [InlineData(BillingPolicies.Checkout)]
    public async Task AddBillingApi_AccessPolicy_RequiresAuthenticatedUser(string name)
    {
        await using var app = WebApplication.BuildBillingApi();
        var provider = app.Services.GetRequiredService<IAuthorizationPolicyProvider>();

        var policy = await provider.GetPolicyAsync(name);

        Assert.NotNull(policy);
        Assert.Contains(policy.Requirements, requirement =>
            requirement.GetType().Name == "DenyAnonymousAuthorizationRequirement");
    }

    [Fact]
    public void References_Api_ExcludeOtherHosts()
    {
        var references = typeof(Program).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is "Billing.Worker" or "Billing.Cli");
    }
}
