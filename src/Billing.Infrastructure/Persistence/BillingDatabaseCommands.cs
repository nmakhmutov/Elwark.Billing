using System.Text;
using Billing.Domain.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Persistence;

public sealed class BillingDatabaseCommands(BillingDbContext context)
{
    public async Task MigrateAsync(string? role, CancellationToken cancellationToken)
    {
        if (role.IsEmpty || Encoding.UTF8.GetByteCount(role) > 63 || role.Contains('\0'))
            throw new InvalidOperationException("Persistence:RuntimeRole must identify a PostgreSQL role.");

        var database = context.Database;
        var runtime = await database.IsRuntimeRoleAsync(role, cancellationToken);
        if (!runtime)
            throw new InvalidOperationException("Persistence:RuntimeRole requires a separate restricted role.");

        var known = database.GetMigrations().ToArray();
        var applied = await database.GetAppliedMigrationsAsync(cancellationToken);
        if (applied.Except(known, StringComparer.Ordinal).IsNotEmpty)
            throw new InvalidOperationException("Unknown billing migration.");

        await database.MigrateAsync(cancellationToken);
        await using var transaction = await database.BeginTransactionAsync(cancellationToken);
        await database.GrantRuntimeAccessAsync(role, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task VerifyAsync(CancellationToken cancellationToken)
    {
        var database = context.Database;
        var known = database.GetMigrations();
        var applied = await database.GetAppliedMigrationsAsync(cancellationToken);
        if (!known.SequenceEqual(applied, StringComparer.Ordinal))
            throw new InvalidOperationException("Billing migration history mismatch.");

        var permitted = await database.HasRuntimeAccessAsync(cancellationToken);
        if (!permitted)
            throw new InvalidOperationException("Billing runtime database privileges mismatch.");
    }
}
