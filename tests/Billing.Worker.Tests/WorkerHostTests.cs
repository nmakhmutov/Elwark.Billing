using Billing.Worker.Hosting;
using Billing.Worker.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quartz;
using Quartz.Impl;

namespace Billing.Worker.Tests;

public sealed class WorkerHostTests
{
    private const string LoopbackUrl = "http://127.0.0.1:0";
    private const string SecureEndpoint = "https://api.test:8081";
    private const string SchedulerName = "Elwark.Billing.Worker";

    [Fact]
    public async Task Start_NoConnectionString_StartsScheduler()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var application = BuildWorker();

        await application.StartAsync(cancellationToken);

        var factory = application.Services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(cancellationToken);
        var status = await scheduler.GetStatus(cancellationToken);
        Assert.Equal(SchedulerStatus.Running, status);
    }

    [Fact]
    public async Task AddBillingWorker_Scheduler_UsesOneRamStoreScheduler()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var application = BuildWorker();
        var factory = application.Services.GetRequiredService<ISchedulerFactory>();
        var scheduler = await factory.GetScheduler(cancellationToken);

        var metadata = await scheduler.GetMetadata(cancellationToken);

        Assert.Equal(SchedulerName, metadata.SchedulerName);
        Assert.Equal(typeof(RAMJobStore), Type.GetType(metadata.JobStoreTypeName));
        Assert.False(metadata.JobStorePersistent);
        Assert.False(metadata.JobStoreClustered);
    }

    [Theory]
    [InlineData(WorkerHealthExtensions.HealthPath)]
    [InlineData(WorkerHealthExtensions.ReadyPath)]
    public async Task MapBillingWorkerHealth_Probe_ShortCircuits(string path)
    {
        await using var application = BuildWorker();

        application.MapBillingWorkerHealth();

        var endpoint = Assert.Single(
            ((IEndpointRouteBuilder)application).DataSources
                .SelectMany(source => source.Endpoints)
                .OfType<RouteEndpoint>(),
            candidate => candidate.RoutePattern.RawText == path
        );
        Assert.NotNull(endpoint.Metadata.GetMetadata<IShortCircuitMetadata>());
    }

    [Fact]
    public void References_Worker_ExcludeInfrastructureAndDatabaseLibraries()
    {
        var assemblies = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(Path.GetFileNameWithoutExtension)
            .ToList();

        Assert.DoesNotContain(assemblies, name => name!.StartsWith("Billing.Infrastructure", StringComparison.Ordinal)
            || name.StartsWith("Billing.Application", StringComparison.Ordinal)
            || name.StartsWith("Billing.Domain", StringComparison.Ordinal)
            || name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            || name.StartsWith("Npgsql", StringComparison.Ordinal));
    }

    private static WebApplication BuildWorker()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production
        });
        builder.WebHost.UseUrls(LoopbackUrl);
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [WorkerServices.MaintenanceEndpointKey] = SecureEndpoint,
            [WorkerServices.TokenEndpointKey] = WorkerServices.TokenEndpoint,
            [WorkerServices.ClientSecretKey] = WorkerServices.ClientSecret
        });
        builder.AddBillingWorker();
        builder.Services.AddSingleton(
            new BillingMaintenanceService.BillingMaintenanceServiceClient((CallInvoker)new FakeMaintenanceService())
        );

        return builder.Build();
    }
}
