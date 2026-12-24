using Billing.Api.Hosting;
using Billing.Infrastructure.Persistence;
using Billing.Tests.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;

namespace Billing.Integration.Tests.Support;

internal sealed class BillingFactory(
    string connectionString = BillingFactory.UnavailableDatabase,
    string environment = "Production",
    bool fake = false,
    string authority = BillingFactory.Issuer,
    bool trustRoot = true,
    string grpcUrl = "https://*:8081",
    Dictionary<string, string?>? overrides = null
) : WebApplicationFactory<Program>
{
    internal const string Issuer = "https://identity.example.test/";
    internal const string UnavailableDatabase = "Host=127.0.0.1;Port=1;Database=billing;Timeout=1;Pooling=false";

    private Dictionary<string, string?> Settings
    {
        get
        {
            var settings = new Dictionary<string, string?>
            {
                [PostgresConnectionSettings.ConnectionStringKey] = connectionString,
                ["Billing:Identity:Authority"] = authority,
                ["Billing:Providers:Fake:Enabled"] = fake.ToString(),
                ["Billing:PublicOrigin"] = "https://localhost",
                ["Network:PublicHost"] = "localhost",
                ["Network:GrpcAllowedHosts"] = "localhost",
                ["Kestrel:Endpoints:Health:Url"] = "http://*:8080",
                ["Kestrel:Endpoints:Grpc:Url"] = grpcUrl,
                ["Kestrel:Endpoints:Grpc:Protocols"] = "Http2",
                ["Kestrel:Endpoints:Grpc:SslProtocols:0"] = "Tls13"
            };
            if (trustRoot)
                settings[PostgresConnectionSettings.RootCertificateKey] = new TestCertificate().Pem;

            foreach (var (key, value) in overrides ?? [])
                settings[key] = value;

            return settings;
        }
    }

    public async Task StartHostAsync(CancellationToken cancellationToken)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = environment });
        builder.Configuration.AddInMemoryCollection(Settings);
        builder.AddBillingApi();
        await using var app = builder.Build();
        app.UseBillingApi();
        app.MapBillingEndpoints();
        await app.StartAsync(cancellationToken);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        foreach (var (key, value) in Settings)
            builder.UseSetting(key, value);
    }
}
