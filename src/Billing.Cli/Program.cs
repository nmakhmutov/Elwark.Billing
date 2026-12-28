using System.Runtime.InteropServices;
using Billing.Application;
using Billing.Application.Catalog.SeedFakeCatalog;
using Billing.Infrastructure.Configuration;
using Billing.Infrastructure.Persistence;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Billing.Cli;

internal sealed class Program
{
    internal static async Task<int> Main(string[] args)
    {
        if (args is not ["migrate" or "verify-database"])
        {
            await Console.Error.WriteLineAsync("Usage: Billing.Cli migrate | verify-database");

            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        using var terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, Cancel);
        using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, Cancel);
        try
        {
            var builder = Host.CreateApplicationBuilder();
            builder.Logging.ClearProviders();
            builder.Services.AddBillingDatabaseCommands();
            builder.Services.AddBillingApplication();
            builder.ConfigureContainer(new DefaultServiceProviderFactory(new ServiceProviderOptions
            {
                ValidateScopes = true
            }));
            using var host = builder.Build();
            await using var scope = host.Services.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<BillingDatabaseCommands>();
            if (args is ["verify-database"])
                await database.VerifyAsync(cancellation.Token);
            else
            {
                var seed = ShouldSeedFakeCatalog(builder);
                await database.MigrateAsync(builder.Configuration["Persistence:RuntimeRole"], cancellation.Token);
                if (seed)
                {
                    var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                    var result = await sender.Send(new SeedFakeCatalogCommand(), cancellation.Token);
                    if (result.IsFailure)
                        throw new InvalidOperationException("Fake catalog seed failed.");
                }
            }

            return 0;
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync($"Database command failed ({exception.GetType().Name}).");

            return 1;
        }

        void Cancel(PosixSignalContext context)
        {
            context.Cancel = true;
            cancellation.Cancel();
        }
    }

    internal static bool ShouldSeedFakeCatalog(IHostApplicationBuilder builder) =>
        builder.Environment.IsDevelopment() || (builder.Environment.IsStaging() && builder.ValidateFakeProvider());
}
