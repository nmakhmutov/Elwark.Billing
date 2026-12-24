using Billing.Application;
using Billing.Infrastructure.Caching;
using Billing.Infrastructure.Configuration;
using Billing.Infrastructure.Health;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Providers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure;

public static class BillingInfrastructureRegistration
{
    extension(IHostApplicationBuilder builder)
    {
        public IHostApplicationBuilder AddBillingInfrastructure()
        {
            var fake = builder.ValidateFakeProvider();
            builder.Services.AddBillingPersistence();
            builder.Services.AddBillingDataAccess();
            builder.Services.AddBillingProviders(fake);
            builder.Services.AddBillingHybridCache();
            builder.Services.AddBillingHealthChecks();
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

            return builder;
        }
    }
}
