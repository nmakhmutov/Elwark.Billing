using Billing.Application.Checkouts;
using Billing.Application.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal static class ProviderRegistration
{
    extension(IServiceCollection services)
    {
        public void AddBillingProviders(bool fake)
        {
            services.AddSingleton(provider => new CheckoutPolicy(
                provider.GetRequiredService<IHostEnvironment>().IsDevelopment()
            ));
            if (!fake)
                return;

            services.AddSingleton<IValidateOptions<FakeProviderOptions>, FakeProviderOptions.Validator>();
            services.AddOptions<FakeProviderOptions>()
                .BindConfiguration(FakeProviderOptions.SectionPath)
                .ValidateOnStart();
            services.AddSingleton<IPaymentProvider, FakeProvider>();
        }
    }
}
