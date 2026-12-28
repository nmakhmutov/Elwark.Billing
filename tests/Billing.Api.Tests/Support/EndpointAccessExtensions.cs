using Billing.Api.Authorization;
using Grpc.AspNetCore.Server;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;

namespace Billing.Api.Tests.Support;

internal static class EndpointAccessExtensions
{
    private static readonly string[] Policies =
    [
        BillingPolicies.AccountEvents,
        BillingPolicies.ReadReceipts,
        BillingPolicies.ReadOperations,
        BillingPolicies.WriteOperations,
        BillingPolicies.Maintenance,
        BillingPolicies.Checkout
    ];

    extension(WebApplication app)
    {
        internal IReadOnlyList<Endpoint> MappedEndpoints =>
            [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints)];
    }

    extension(IEnumerable<Endpoint> endpoints)
    {
        internal IReadOnlyList<string?> WithoutNamedPolicy =>
            [
                .. endpoints
                    .Where(endpoint => endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)
                    .Where(endpoint => !endpoint.Metadata
                        .GetOrderedMetadata<IAuthorizeData>()
                        .Any(data => Policies.Contains(data.Policy)))
                    .Select(endpoint => endpoint.DisplayName)
            ];

        internal IReadOnlyList<string?> GrpcWithoutRateLimit =>
            [
                .. endpoints
                    .Where(endpoint => endpoint.Metadata.GetMetadata<GrpcMethodMetadata>() is not null)
                    .Where(endpoint => endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName is null
                        || endpoint.Metadata.GetMetadata<DisableRateLimitingAttribute>() is not null)
                    .Select(endpoint => endpoint.DisplayName)
            ];
    }
}
