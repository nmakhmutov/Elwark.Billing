using Billing.Api.Configuration;
using Billing.Api.Grpc;
using Billing.Domain.Extensions;
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace Billing.Api.Hosting;

internal static class NetworkRegistration
{
    extension(WebApplicationBuilder builder)
    {
        internal void AddNetwork()
        {
            var services = builder.Services;
            services.AddSingleton<IValidateOptions<NetworkOptions>, NetworkOptions.Validator>();
            services.AddOptions<NetworkOptions>()
                .BindConfiguration(NetworkOptions.SectionPath)
                .ValidateOnStart();

            builder.WebHost.ConfigureKestrel(kestrel =>
            {
                var network = kestrel.ApplicationServices.GetRequiredService<IOptions<NetworkOptions>>().Value;
                kestrel.ConfigureEndpointDefaults(listen =>
                {
                    if (listen.IPEndPoint?.Port == network.GrpcPort)
                        listen.Protocols = HttpProtocols.Http2;
                });
            });
        }
    }

    extension(WebApplication app)
    {
        internal void UseNetwork()
        {
            var network = app.Services.GetRequiredService<IOptions<NetworkOptions>>().Value;
            if (app.Configuration.GetSection(NetworkOptions.KestrelEndpointsKey).GetChildren().IsEmpty)
            {
                app.Urls.Clear();
                app.Urls.Add($"http://*:{network.PublicPort}");
                app.Urls.Add($"http://*:{network.GrpcPort}");
            }

            app.UseMiddleware<GrpcOnlyMiddleware>();
            if (network.PublicHost.IsNotEmpty)
                app.UseWhen(
                    context => context.Connection.LocalPort != network.GrpcPort,
                    branch => branch.UseHostFilter([new HostString(network.PublicHost).ToUriComponent()])
                );

            var grpcHosts = network.GetGrpcAllowedHosts();
            if (grpcHosts.IsNotEmpty)
                app.UseWhen(
                    context => context.Connection.LocalPort == network.GrpcPort,
                    branch => branch.UseHostFilter(grpcHosts)
                );
        }
    }

    extension(IApplicationBuilder app)
    {
        private void UseHostFilter(IList<string> hosts) =>
            app.UseMiddleware<HostFilteringMiddleware>(
                new FixedOptionsMonitor<HostFilteringOptions>(
                    new HostFilteringOptions
                    {
                        AllowedHosts = hosts,
                        AllowEmptyHosts = false,
                        IncludeFailureMessage = false
                    }
                )
            );
    }
}
