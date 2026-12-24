using System.Reflection;
using Billing.Worker;
using Billing.Worker.Hosting;

WebApplicationBuilder? builder = null;
var started = CancellationToken.None;
try
{
    builder = WebApplication.CreateBuilder(args);
    builder.AddBillingWorker();

    await using var app = builder.Build();
    app.MapBillingWorkerHealth();
    started = app.Lifetime.ApplicationStarted;
    await app.RunAsync();
}
catch (Exception exception) when (Assembly.GetEntryAssembly() == typeof(Program).Assembly)
{
    IHostEnvironment? environment = builder?.Environment;
    environment.LogHostFailure(exception, started.IsCancellationRequested);
    Environment.ExitCode = 1;
}

public partial class Program;
