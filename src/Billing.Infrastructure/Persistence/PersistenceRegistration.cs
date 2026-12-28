using Billing.Infrastructure.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

internal static class PersistenceRegistration
{
    extension(IServiceCollection services)
    {
        public IServiceCollection AddBillingPersistence(Action<NpgsqlConnectionStringBuilder>? configure = null)
        {
            services.AddSingleton<IValidateOptions<DatabaseOptions>>(provider => new DatabaseOptions.Validator(
                provider.GetRequiredService<IHostEnvironment>().RequiresDatabaseCertificate()
            ));
            services.AddOptions<DatabaseOptions>()
                .Configure<IConfiguration>((options, configuration) => options.ReadFrom(configuration))
                .ValidateOnStart();
            services.AddSingleton(provider => provider
                .GetRequiredService<IOptions<DatabaseOptions>>()
                .Value.CreateSettings(provider.GetRequiredService<IHostEnvironment>().RequiresDatabaseCertificate())
            );
            services.AddSingleton(provider => provider
                .GetRequiredService<PostgresConnectionSettings>()
                .CreateDataSource(configure)
            );

            return services.AddDbContext<BillingDbContext>((provider, options) =>
                options.UseBillingPersistence(provider.GetRequiredService<NpgsqlDataSource>())
            );
        }
    }
}
