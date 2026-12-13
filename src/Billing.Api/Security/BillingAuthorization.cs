using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Api.Security;

internal static class BillingAuthorization
{
    internal const string ReadReceipts = "billing.receipts.read";
    internal const string ReadOperations = "billing.admin.read";
    internal const string WriteOperations = "billing.admin.write";
    internal const string MachineAudience = "billing";
    internal const string StaffAudience = "billing-admin";

    extension(IServiceCollection services)
    {
        internal void AddBillingAuthorization(string? authority)
        {
            if (!Uri.TryCreate(authority, UriKind.Absolute, out var issuer)
                || issuer.Scheme != Uri.UriSchemeHttps
                || issuer.UserInfo.Length != 0 || issuer.Query.Length != 0 || issuer.Fragment.Length != 0)
                throw new InvalidOperationException("Billing:Identity:Authority must be an HTTPS issuer.");

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer(options =>
                {
                    options.Authority = issuer.AbsoluteUri;
                    options.MapInboundClaims = false;
                    options.IncludeErrorDetails = false;
                    options.SaveToken = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidAlgorithms = [SecurityAlgorithms.EcdsaSha384],
                        ValidTypes = ["at+jwt"],
                        ValidAudiences = [MachineAudience, StaffAudience],
                        IgnoreTrailingSlashWhenValidatingAudience = false,
                        ValidateIssuerSigningKey = true,
                        TryAllIssuerSigningKeys = false,
                        IssuerValidator = (value, _, _) => value == issuer.AbsoluteUri
                            ? value
                            : throw new SecurityTokenInvalidIssuerException(),
                        RoleClaimType = "role",
                        ClockSkew = TimeSpan.Zero
                    };
                });
            services.AddSingleton<IAuthorizationMiddlewareResultHandler, GrpcAuthorizationResultHandler>();
            var deny = new AuthorizationPolicyBuilder()
                .RequireAssertion(context => context.Resource is HttpContext http && http.GetEndpoint() is null)
                .Build();
            services.AddAuthorizationBuilder()
                .SetDefaultPolicy(deny)
                .SetFallbackPolicy(deny)
                .AddPolicy(ReadReceipts, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireAssertion(context => context.User.IsReceiptsCaller()))
                .AddPolicy(ReadOperations, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole("billing.admin", "billing.viewer")
                    .RequireAssertion(context => context.User.IsOperator(ReadOperations)))
                .AddPolicy(WriteOperations, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole("billing.admin")
                    .RequireAssertion(context => context.User.IsOperator(WriteOperations)));
        }
    }
}
