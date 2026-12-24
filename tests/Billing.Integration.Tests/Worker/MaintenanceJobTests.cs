extern alias worker;

using System.Net;
using System.Net.Http.Json;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Serilog.Core;
using Serilog.Events;
using worker::Billing.Worker;

namespace Billing.Integration.Tests.Worker;

public sealed class MaintenanceJobTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string TokenClientName = "BillingMaintenanceMachineTokens";
    private const string ClientSecret = "test-client-secret";
    private const string ExpectedForm =
        "grant_type=client_credentials&client_id=elwark.billing.worker"
        + $"&client_secret={ClientSecret}&scope=billing.maintenance";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task ClearExpiredCheckoutUrlsJob_RealApi_ClearsTheExpiredUrl()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await using var api = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            [PostgresConnectionSettings.ConnectionStringKey] = Postgres.ConnectionString
        });
        var sink = new ClearedSink();
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Maintenance:Endpoint"] = api.GrpcAddress.AbsoluteUri,
            ["MachineTokens:Endpoint"] = "https://identity.example.test/connect/token",
            ["MachineTokens:ClientSecret"] = ClientSecret
        });
        builder.AddBillingWorker();
        builder.Services.AddSingleton<ILogEventSink>(sink);
        builder.Services.AddHttpClient(TokenClientName)
            .ConfigurePrimaryHttpMessageHandler(() => new TokenEndpoint(api));
        using var host = builder.Build();

        await host.StartAsync(cancellationToken);

        var cleared = await sink.Cleared.WaitAsync(Patience, cancellationToken);
        await host.StopAsync(cancellationToken);
        Assert.Equal("1", cleared);
        Assert.Null(Assert.Single(await Postgres.CheckoutsAsync()).Url);
    }

    private sealed class ClearedSink : ILogEventSink
    {
        private readonly TaskCompletionSource<string> _cleared =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<string> Cleared => _cleared.Task;

        public void Emit(LogEvent logEvent)
        {
            if (logEvent.Properties.TryGetValue("ClearedCount", out var count))
                _cleared.TrySetResult(count.ToString());
        }
    }

    private sealed class TokenEndpoint(ApiHost api) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var form = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (form != ExpectedForm)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);

            var token = api.Issue(TestTokens.Maintenance());

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { access_token = token, token_type = "Bearer", expires_in = 300 })
            };
        }
    }
}
