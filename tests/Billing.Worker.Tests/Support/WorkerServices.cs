using Billing.Worker.Jobs;
using Billing.Worker.Security;
using Elwark.Contracts.Billing.Maintenance.V1;
using Grpc.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Quartz;
using Serilog.Core;

namespace Billing.Worker.Tests.Support;

internal sealed class WorkerServices
{
    public const string MaintenanceEndpoint = "http://api.test:8081";
    public const string TokenEndpoint = "https://identity.test/connect/token";
    public const string ClientSecret = "test-client-secret";

    public const string MaintenanceEndpointKey =
        $"{MaintenanceOptions.SectionPath}:{nameof(MaintenanceOptions.Endpoint)}";

    public const string RootCertificateKey =
        $"{MaintenanceOptions.SectionPath}:{nameof(MaintenanceOptions.RootCertificatePem)}";

    public const string TokenEndpointKey =
        $"{MachineTokenOptions.SectionPath}:{nameof(MachineTokenOptions.Endpoint)}";

    public const string ClientIdKey = $"{MachineTokenOptions.SectionPath}:{nameof(MachineTokenOptions.ClientId)}";

    public const string ClientSecretKey =
        $"{MachineTokenOptions.SectionPath}:{nameof(MachineTokenOptions.ClientSecret)}";

    public const string IntervalKey =
        $"{WorkerOptions.SectionPath}:{nameof(WorkerOptions.ClearExpiredCheckoutUrlsInterval)}";

    public const string ProviderEventsIntervalKey =
        $"{WorkerOptions.SectionPath}:{nameof(WorkerOptions.ProcessProviderEventsInterval)}";

    public const string DeliveryIntervalKey =
        $"{WorkerOptions.SectionPath}:{nameof(WorkerOptions.DeliverBillingEventsInterval)}";

    private readonly Dictionary<string, string?> _settings = new()
    {
        [MaintenanceEndpointKey] = MaintenanceEndpoint,
        [TokenEndpointKey] = TokenEndpoint,
        [ClientSecretKey] = ClientSecret
    };

    private string _environment = Environments.Development;
    private FakeMaintenanceService? _service;
    private HttpMessageHandler? _tokenEndpoint;
    private TimeProvider? _clock;

    public CollectingSink Log { get; } = new();

    public WorkerServices With(string key, string value)
    {
        _settings[key] = value;

        return this;
    }

    public WorkerServices In(string environment)
    {
        _environment = environment;

        return this;
    }

    public WorkerServices With(FakeMaintenanceService service)
    {
        _service = service;

        return this;
    }

    public WorkerServices WithTokenEndpoint(HttpMessageHandler handler)
    {
        _tokenEndpoint = handler;

        return this;
    }

    public WorkerServices WithClock(TimeProvider clock)
    {
        _clock = clock;

        return this;
    }

    public ServiceProvider Build()
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = _environment,
            DisableDefaults = true
        });
        builder.Configuration.AddInMemoryCollection(_settings);
        if (_clock is not null)
            builder.Services.AddSingleton(_clock);

        builder.AddBillingWorker();
        builder.Services.AddSingleton<ILogEventSink>(Log);
        builder.Services.AddSingleton<IHostApplicationLifetime, StoppableLifetime>();
        builder.Services.AddTransient<ClearExpiredCheckoutUrlsJob>();
        builder.Services.AddTransient<ProcessProviderEventsJob>();
        builder.Services.AddTransient<DeliverBillingEventsJob>();
        if (_service is not null)
            builder.Services.AddSingleton(
                new BillingMaintenanceService.BillingMaintenanceServiceClient((CallInvoker)_service)
            );

        if (_tokenEndpoint is { } tokenEndpoint)
            builder.Services.AddHttpClient(MachineTokenProvider.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(() => tokenEndpoint);

        return builder.Services.BuildServiceProvider();
    }
}
