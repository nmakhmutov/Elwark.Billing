using System.Runtime.InteropServices;
using Billing.Application.Catalog.SeedDevelopmentCatalog;
using Billing.Infrastructure.Persistence;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Hosting;

internal static class DatabaseMigrationExtensions
{
    extension(WebApplication app)
    {
        private async Task SeedDevelopmentCatalogAsync(CancellationToken cancellationToken)
        {
            await using var scope = app.Services.CreateAsyncScope();
            var sender = scope.ServiceProvider.GetRequiredService<ISender>();
            var result = await sender.Send(new SeedDevelopmentCatalogCommand(), cancellationToken);
            if (result.IsFailure)
                throw new InvalidOperationException("The development catalogue was not seeded.");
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
                if (app.Environment.IsDevelopment())
                    await app.SeedDevelopmentCatalogAsync(cancellation.Token);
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
