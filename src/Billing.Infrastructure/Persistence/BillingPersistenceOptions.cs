using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

internal static class BillingPersistenceOptions
{
    extension(DbContextOptionsBuilder options)
    {
        public DbContextOptionsBuilder UseBillingPersistence(string connectionString) =>
            options
                .UseNpgsql(connectionString, npgsql => npgsql.ConfigureDataSource(builder => builder.UseBillingJson()))
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(new RowLockInterceptor());

        public DbContextOptionsBuilder UseBillingPersistence(NpgsqlDataSource dataSource) =>
            options
                .UseNpgsql(dataSource)
                .UseSnakeCaseNamingConvention()
                .AddInterceptors(new RowLockInterceptor());
    }
}
