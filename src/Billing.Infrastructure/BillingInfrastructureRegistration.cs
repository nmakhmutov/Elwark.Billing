using Billing.Application;
using Billing.Application.Maintenance.ClearExpiredCheckoutUrls;
using Billing.Infrastructure.Caching;
using Billing.Infrastructure.Configuration;
using Billing.Infrastructure.Health;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Billing.Infrastructure;

public static class BillingInfrastructureRegistration
{
    extension(IHostApplicationBuilder builder)
    {
        public IHostApplicationBuilder AddBillingInfrastructure()
        {
            builder.ValidateFakeProvider();
            builder.Services.AddBillingPersistence();
            builder.Services.AddBillingHybridCache();
            builder.Services.AddBillingHealthChecks();
            builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();
            builder.Services.AddScoped<IExpiredCheckoutUrlRepository, ExpiredCheckoutUrlRepository>();

            return builder;
        }
    }
}
