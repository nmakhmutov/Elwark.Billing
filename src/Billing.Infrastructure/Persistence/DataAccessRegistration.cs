using Billing.Application.Catalog;
using Billing.Application.Checkouts;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Application.Providers;
using Billing.Infrastructure.Readers;
using Billing.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Infrastructure.Persistence;

internal static class DataAccessRegistration
{
    extension(IServiceCollection services)
    {
        public void AddBillingDataAccess()
        {
            services.AddScoped<IOfferRepository, OfferRepository>();
            services.AddScoped<IPaymentProviderRepository, PaymentProviderRepository>();
            services.AddScoped<ICheckoutRepository, CheckoutRepository>();
            services.AddScoped<IOfferReader, OfferReader>();
            services.AddScoped<ICheckoutReader, CheckoutReader>();
            services.AddScoped<IExpiredCheckoutUrlRepository, ExpiredCheckoutUrlRepository>();
        }
    }
}
