using System.Net.Security;
using System.Security.Authentication;
using Billing.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Security;

public static class MachineTokenRegistration
{
    private static readonly TimeSpan TokenRequestTimeout = TimeSpan.FromSeconds(10);

    extension(IServiceCollection services)
    {
        public void AddBillingMachineTokens(Func<IServiceProvider, bool> required)
        {
            services.AddSingleton<IValidateOptions<MachineTokenOptions>>(provider =>
                new MachineTokenOptions.Validator(required(provider))
            );
            services.AddOptions<MachineTokenOptions>()
                .BindConfiguration(MachineTokenOptions.SectionPath)
                .ValidateOnStart();
            services.AddBillingHybridCache();
            services.AddSingleton<MachineTokenProvider>();
            services.AddHttpClient(
                    MachineTokenProvider.HttpClientName,
                    client => client.Timeout = TokenRequestTimeout
                )
                .RemoveAllLoggers()
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    UseProxy = false,
                    SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls13 }
                });
        }
    }
}
