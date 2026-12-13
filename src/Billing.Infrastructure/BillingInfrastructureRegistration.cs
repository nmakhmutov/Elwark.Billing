using Billing.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Infrastructure;

public static class BillingInfrastructureRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingInfrastructure(string connectionString)
        {
            services.AddBillingApplication();
            services.AddDbContext<BillingDbContext>(options =>
                options.UseNpgsql(connectionString).UseSnakeCaseNamingConvention());

            return services;
        }
    }
}
