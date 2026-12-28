using Billing.Api.Authorization;
using Billing.Api.Configuration;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Api.Authentication;

internal static class AuthenticationRegistration
{
    private const string AccessTokenType = "at+jwt";

    extension(IServiceCollection services)
    {
        internal void AddTokenAuthentication()
        {
            services.AddOptionsWithValidateOnStart<IdentityOptions, IdentityOptions.Validator>()
                .BindConfiguration(IdentityOptions.SectionPath);
            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
                .AddJwtBearer();
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
                .Configure<IOptions<IdentityOptions>>((options, identity) =>
                {
                    var issuer = identity.Value.Issuer;
                    options.Authority = issuer;
                    options.MapInboundClaims = false;
                    options.IncludeErrorDetails = false;
                    options.SaveToken = false;
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidAlgorithms = [SecurityAlgorithms.EcdsaSha384],
                        ValidTypes = [AccessTokenType],
                        ValidAudiences =
                        [
                            BillingPolicies.MachineAudience,
                            BillingPolicies.StaffAudience,
                            BillingPolicies.MaintenanceAudience,
                            BillingPolicies.AccountEventsAudience
                        ],
                        IgnoreTrailingSlashWhenValidatingAudience = false,
                        ValidateIssuerSigningKey = true,
                        TryAllIssuerSigningKeys = false,
                        IssuerValidator = (value, _, _) => value == issuer
                            ? value
                            : throw new SecurityTokenInvalidIssuerException(),
                        RoleClaimType = "role",
                        ClockSkew = TimeSpan.Zero
                    };
                });
        }
    }
}
