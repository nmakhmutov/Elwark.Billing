using System.Text.Json;
using Billing.Application;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Billing.Infrastructure;

public static class BillingInfrastructureRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingInfrastructure(string connectionString)
        {
            services.AddBillingApplication();
            var dataSourceBuilder = new NpgsqlDataSourceBuilder(connectionString);
            dataSourceBuilder.ConfigureJsonOptions(new JsonSerializerOptions { AllowOutOfOrderMetadataProperties = true });
            dataSourceBuilder.EnableDynamicJson(jsonbClrTypes: [typeof(IBillingEventPayload)]);
            services.AddSingleton(_ => dataSourceBuilder.Build());
            services.AddDbContext<BillingDbContext>((provider, options) =>
                options.UseNpgsql(provider.GetRequiredService<NpgsqlDataSource>()).UseSnakeCaseNamingConvention());

            return services;
        }
    }
}
