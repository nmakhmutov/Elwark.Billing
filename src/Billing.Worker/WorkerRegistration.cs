using System.Data.Common;
using Billing.Infrastructure;
using Npgsql;
using Quartz;
using Serilog;
using Serilog.Events;

namespace Billing.Worker;

internal static class WorkerRegistration
{
    extension(IHostApplicationBuilder builder)
    {
        public void AddBillingWorker()
        {
            var connectionString = builder.GetBillingConnection();
            var services = builder.Services;
            services.AddSerilog((_, logger) => logger
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .WriteTo.Console()
            );
            services.AddSingleton<DbDataSource>(_ => NpgsqlDataSource.Create(connectionString));
            services.AddQuartz(quartz =>
            {
                quartz.ConfigureScheduler(scheduler => scheduler.InstanceName = "Elwark.Billing.Worker");
                quartz.UsePersistentStore(store =>
                {
                    store.UsePostgres(database => database.UseRegisteredDataSource = true);
                    store.ConfigureStore(options => options.TablePrefix = "qrtz_");
                    store.UseSystemTextJsonSerializer();
                    store.UseClustering(_ => { });
                });
            });
            services.AddHealthChecks().AddQuartz(_ => { });
            services.AddQuartzHostedService(options =>
            {
                options.AwaitApplicationStarted = false;
                options.WaitForJobsToComplete = true;
            });
        }
    }
}
