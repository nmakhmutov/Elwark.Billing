using Billing.Api.Configuration;
using Billing.Application.Delivery;
using Billing.Domain.Extensions;
using Billing.Infrastructure.Security;
using Microsoft.Extensions.Options;

namespace Billing.Api.Grpc.Clients;

internal static class BillingEventDeliveryRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddBillingEventDelivery()
        {
            services.AddBillingMachineTokens(provider => provider
                .GetRequiredService<IOptions<ProductsOptions>>()
                .Value
                .Products
                .Any(product => product.EventsEndpoint.IsNotEmpty));
            services.AddSingleton<ProductEventChannels>();
            services.AddSingleton<IBillingEventSender, BillingEventSender>();
        }
    }
}
