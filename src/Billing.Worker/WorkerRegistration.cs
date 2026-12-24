using System.Net.Security;
using System.Security.Authentication;
using Billing.Worker.Caching;
using Billing.Worker.Hosting;
using Billing.Worker.Jobs;
using Billing.Worker.Scheduling;
using Billing.Worker.Security;
using Elwark.Contracts.Billing.Maintenance.V1;
using Microsoft.Extensions.Options;
using Quartz;

namespace Billing.Worker;

internal static class WorkerRegistration
{
    internal const string SchedulerName = "Elwark.Billing.Worker";

    private static readonly TimeSpan TokenRequestTimeout = TimeSpan.FromSeconds(10);

    extension(IHostApplicationBuilder builder)
    {
        public void AddBillingWorker()
        {
            builder.AddLogging();
            var services = builder.Services;
            services.AddOptions<WorkerOptions>()
                .BindConfiguration(WorkerOptions.SectionPath)
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<MaintenanceOptions>>(
                new MaintenanceOptions.Validator(!builder.Environment.IsDevelopment())
            );
            services.AddOptions<MaintenanceOptions>()
                .BindConfiguration(MaintenanceOptions.SectionPath)
                .ValidateOnStart();
            services.AddSingleton<IValidateOptions<MachineTokenOptions>, MachineTokenOptions.Validator>();
            services.AddOptions<MachineTokenOptions>()
                .BindConfiguration(MachineTokenOptions.SectionPath)
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.AddBillingWorkerHybridCache();
            services.AddSingleton<MaintenanceTransport>();
            services.AddSingleton<MachineTokenProvider>();
            services.AddTransient<MachineTokenHandler>();
            services.AddHttpClient(
                    MachineTokenProvider.HttpClientName,
                    client => client.Timeout = TokenRequestTimeout
                )
                .RemoveAllLoggers()
                .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
                {
                    AllowAutoRedirect = false,
                    SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = SslProtocols.Tls13 }
                });
            services.AddGrpcClient<BillingMaintenanceService.BillingMaintenanceServiceClient>((provider, client) =>
                    client.Address = provider.GetRequiredService<IOptions<MaintenanceOptions>>().Value.Endpoint
                )
                .ConfigurePrimaryHttpMessageHandler(provider =>
                    provider.GetRequiredService<MaintenanceTransport>().CreateHandler()
                )
                .ConfigureChannel(channel => channel.ThrowOperationCanceledOnCancellation = true)
                .AddHttpMessageHandler<MachineTokenHandler>()
                .RemoveAllLoggers();
            services.AddQuartz(quartz =>
            {
                quartz.ConfigureScheduler(scheduler => scheduler.InstanceName = SchedulerName);
                quartz.UseInMemoryStore();
                quartz.ScheduleEvery<ClearExpiredCheckoutUrlsJob>(options => options.ClearExpiredCheckoutUrlsInterval);
                quartz.ScheduleEvery<ProcessProviderEventsJob>(options => options.ProcessProviderEventsInterval);
                quartz.ScheduleEvery<DeliverBillingEventsJob>(options => options.DeliverBillingEventsInterval);
            });
            services.AddHealthChecks()
                .AddCheck<SchedulerStartedHealthCheck>(
                    SchedulerStartedHealthCheck.Name,
                    tags: [WorkerHealthExtensions.ReadyTag]
                );
            services.AddQuartzHostedService(options =>
            {
                options.AwaitApplicationStarted = false;
                options.WaitForJobsToComplete = true;
            });
            builder.ConfigureContainer(
                new DefaultServiceProviderFactory(
                    new ServiceProviderOptions
                    {
                        ValidateScopes = true,
                        ValidateOnBuild = true
                    }
                )
            );
        }
    }
}
