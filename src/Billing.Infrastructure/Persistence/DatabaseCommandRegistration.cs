using Billing.Application;
using Billing.Application.Catalog;
using Billing.Application.Providers;
using Billing.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Infrastructure.Persistence;

public static class DatabaseCommandRegistration
{
    extension(IServiceCollection services)
    {
        public void AddBillingDatabaseCommands()
        {
            services.AddBillingPersistence(connection =>
            {
                connection.Pooling = true;
                connection.MinPoolSize = 0;
                connection.MaxPoolSize = 2;
                connection.Timeout = 15;
                connection.CommandTimeout = 120;
            });
            services.AddScoped<BillingDatabaseCommands>();
            services.AddScoped<IOfferRepository, OfferRepository>();
            services.AddScoped<IPaymentProviderRepository, PaymentProviderRepository>();
            services.AddScoped<IUnitOfWork, UnitOfWork>();
        }
    }
}
