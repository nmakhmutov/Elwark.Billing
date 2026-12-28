using Billing.Application.Checkouts;
using Billing.Application.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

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
            services.AddScoped<ICheckoutClosure, FakeCheckoutClosure>();
            if (!fake)
                return;

            services.AddOptionsWithValidateOnStart<FakeProviderOptions, FakeProviderOptions.Validator>()
                .BindConfiguration(FakeProviderOptions.SectionPath);
            services.AddOptionsWithValidateOnStart<FakeWebhookOptions, FakeWebhookOptions.Validator>()
                .BindConfiguration(FakeWebhookOptions.SectionPath);
            services.AddSingleton<FakeProvider>();
            services.AddSingleton<IPaymentProvider>(provider => provider.GetRequiredService<FakeProvider>());
            services.AddScoped<FakeRefundProvider>();
            services.AddScoped<IPaymentRefunds>(provider => provider.GetRequiredService<FakeRefundProvider>());
            services.AddScoped<IPaymentRefundStatus>(provider => provider.GetRequiredService<FakeRefundProvider>());
            services.AddSingleton<IPaymentSimulator>(provider => provider.GetRequiredService<FakeProvider>());
            services.AddSingleton<IPaymentWebhook, FakeWebhook>();
        }
    }
}
