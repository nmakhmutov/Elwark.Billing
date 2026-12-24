using Billing.Api.Hosting;
using Billing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;

namespace Billing.Api.Tests.Support;

internal static class ApiApplication
{
    private const string ConnectionString = "Host=127.0.0.1;Port=1;Database=billing";
    private const string Authority = "https://identity.example.test/";

    extension(WebApplication)
    {
        internal static WebApplication BuildBillingApi()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                EnvironmentName = Environments.Development
            });
            builder.Configuration[PostgresConnectionSettings.ConnectionStringKey] = ConnectionString;
            builder.Configuration["Billing:Identity:Authority"] = Authority;
            builder.Configuration["Billing:Products:0:Id"] = "folio";
            builder.Configuration["Billing:Products:0:ClientId"] = "elwark.folio.api";
            builder.Configuration["Billing:Products:0:ReturnOrigins:0"] = "https://folio.example.test";
            builder.AddBillingApi();
            var app = builder.Build();
            app.MapBillingEndpoints();

            return app;
        }
    }
}
