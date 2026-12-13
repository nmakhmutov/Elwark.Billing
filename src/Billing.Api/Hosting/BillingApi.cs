using System.Runtime.InteropServices;
using Billing.Api.Security;
using Billing.Infrastructure;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Serilog.Events;

namespace Billing.Api.Hosting;

internal static class BillingApi
{
    extension(WebApplicationBuilder builder)
    {
        internal void AddBillingApi()
        {
            var connectionString = builder.GetBillingConnection();

            builder.Services.AddSerilog(options => options
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.EntityFrameworkCore", LogEventLevel.Fatal)
                .MinimumLevel.Override("Microsoft.AspNetCore.Authentication", LogEventLevel.Fatal)
                .WriteTo.Console()
            );
            builder.Services.AddBillingInfrastructure(connectionString);
            builder.Services.AddHealthChecks()
                .AddCheck<DatabaseReadiness>("billing", timeout: TimeSpan.FromSeconds(5));
            builder.Services.AddGrpc();
            builder.Services.AddBillingAuthorization(builder.Configuration["Billing:Identity:Authority"]);
            builder.Services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
                context.ProblemDetails.Extensions["code"] = "internal_error");
            builder.Services.AddExceptionHandler<ApiExceptionHandler>();
        }
    }

    extension(WebApplication app)
    {
        internal WebApplication MapBillingApi()
        {
            app.UseExceptionHandler();
            app.UseAuthentication();
            app.UseAuthorization();
            app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
            app.MapHealthChecks("/health/ready").AllowAnonymous();

            return app;
        }

        internal async Task MigrateBillingDatabaseAsync()
        {
            using var cancellation = new CancellationTokenSource();
            using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Cancel);
            using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Cancel);
            try
            {
                await using var scope = app.Services.CreateAsyncScope();
                var database = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
                await database.Database.MigrateAsync(cancellation.Token);
            }
            catch (Exception exception)
            {
                await Console.Error.WriteLineAsync($"Migration failed: {exception.GetType().Name}");
                Environment.ExitCode = 1;
            }

            void Cancel(PosixSignalContext context)
            {
                context.Cancel = true;
                cancellation.Cancel();
            }
        }
    }
}
