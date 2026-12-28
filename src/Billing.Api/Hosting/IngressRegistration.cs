using Billing.Api.Configuration;
using Billing.Api.Errors;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal static class IngressRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddIngress()
        {
            services.AddOptionsWithValidateOnStart<IngressOptions, IngressOptions.Validator>()
                .BindConfiguration(IngressOptions.SectionPath);

            services.AddOptions<ForwardedHeadersOptions>()
                .Configure<IConfiguration, IOptions<IngressOptions>>((options, configuration, ingress) =>
                    options.ApplyTrustedIngress(configuration, ingress.Value))
                .Validate<IHostEnvironment>(
                    (options, environment) => environment.IsDevelopment() || !options.TrustsAnySource(),
                    $"`{IngressOptions.KnownNetworksKey}` or `{IngressOptions.KnownProxiesKey}` is required "
                    + $"in {TrustedIngress.TrustedProxyMode} mode outside Development."
                )
                .ValidateOnStart();
        }
    }

    extension(WebApplication app)
    {
        internal void UseIngress()
        {
            var network = app.Services.GetRequiredService<IOptions<NetworkOptions>>().Value;
            app.UseWhen(
                context => context.Connection.LocalPort != network.GrpcPort,
                static branch => branch.UseForwardedHeaders()
            );
        }
    }
}
