using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Support;

internal static class LockWaiting
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    extension(PostgresFixture postgres)
    {
        internal async Task WaitUntilBlockedAsync(int sessions)
        {
            using var bound = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            bound.CancelAfter(Bound);
            await using var scope = postgres.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            var waiting = context.Database.SqlQuery<int>(
                $"""
                SELECT count(*)::int AS "Value" FROM pg_stat_activity
                WHERE datname = current_database() AND wait_event_type = 'Lock'
                """
            );
            while (await waiting.SingleAsync(bound.Token) < sessions)
                await Task.Delay(PollInterval, bound.Token);
        }
    }
}
