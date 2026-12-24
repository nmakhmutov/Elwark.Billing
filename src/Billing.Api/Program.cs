using System.Reflection;
using Billing.Api.Hosting;

WebApplicationBuilder? builder = null;
try
{
    builder = WebApplication.CreateBuilder(args);
    builder.AddBillingApi();

    await using var app = builder.Build();
    if (args is ["--migrate-database"])
        await app.MigrateBillingDatabaseAsync();
    else
    {
        app.UseBillingApi();
        app.MapBillingEndpoints();
        await app.RunAsync();
    }
}
catch (Exception exception) when (Assembly.GetEntryAssembly() == typeof(Program).Assembly)
{
    IHostEnvironment? environment = builder?.Environment;
    environment.LogStartupFailure(exception);
    Environment.ExitCode = 1;
}

public partial class Program;
