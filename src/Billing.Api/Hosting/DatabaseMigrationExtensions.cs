using System.Runtime.InteropServices;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Hosting;

internal static class DatabaseMigrationExtensions
{
    extension(WebApplication app)
    {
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
