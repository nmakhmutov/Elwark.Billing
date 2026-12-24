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
            services.AddSingleton<IValidateOptions<FakeWebhookOptions>, FakeWebhookOptions.Validator>();
            services.AddOptions<FakeWebhookOptions>()
                .BindConfiguration(FakeWebhookOptions.SectionPath)
                .ValidateOnStart();
            services.AddSingleton<FakeProvider>();
            services.AddSingleton<IPaymentProvider>(provider => provider.GetRequiredService<FakeProvider>());
            services.AddSingleton<IPaymentRefunds>(provider => provider.GetRequiredService<FakeProvider>());
            services.AddSingleton<IPaymentSimulator>(provider => provider.GetRequiredService<FakeProvider>());
            services.AddSingleton<IPaymentWebhook, FakeWebhook>();
        }
    }
}
