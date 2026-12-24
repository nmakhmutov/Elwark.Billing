using System.Data;
using Billing.Application;
using Billing.Domain.Orders;
using Billing.Domain.Orders.Events;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace Billing.Infrastructure.Persistence;

public sealed partial class UnitOfWork(
    BillingDbContext context,
    ILogger<UnitOfWork> logger
) : IUnitOfWork
{
    public Task<TransactionOutcome<T>.CommitOutcome> ExecuteAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken
    ) =>
        GuardAsync<T, TransactionOutcome<T>.CommitOutcome>(
            async () =>
            {
                await using var transaction = await BeginAsync(cancellationToken);
                var value = await action(cancellationToken);

                var result = await CommitAsync(transaction, value, cancellationToken);

                return result;
            },
            static conflict => conflict
        );

    public Task<TransactionOutcome<T>> TryExecuteAsync<T>(
        Func<CancellationToken, Task<TransactionStep<T>>> action,
        CancellationToken cancellationToken
    ) =>
        GuardAsync<T, TransactionOutcome<T>>(
            () => TryCommitAsync(action, cancellationToken),
            static conflict => conflict
        );

    private async Task<TransactionOutcome<T>> TryCommitAsync<T>(
        Func<CancellationToken, Task<TransactionStep<T>>> action,
        CancellationToken cancellationToken
    )
    {
        await using var transaction = await BeginAsync(cancellationToken);
        var step = await action(cancellationToken);

        return step switch
        {
            TransactionStep<T>.CommitStep commit =>
                await CommitAsync(transaction, commit.Value, cancellationToken),
            TransactionStep<T>.RollbackStep rollback =>
                await RollbackStepAsync(transaction, rollback, cancellationToken)
        };
    }

    private static async Task<TransactionOutcome<T>> RollbackStepAsync<T>(
        IDbContextTransaction transaction,
        TransactionStep<T>.RollbackStep rollback,
        CancellationToken cancellationToken
    )
    {
        await transaction.RollbackAsync(cancellationToken);

        return TransactionOutcome<T>.Refused.Create(rollback.Value);
    }

    private async Task<TransactionOutcome<T>.Committed> CommitAsync<T>(
        IDbContextTransaction transaction,
        T value,
        CancellationToken cancellationToken
    )
    {
        StageOrderEvents();
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return TransactionOutcome<T>.Committed.Create(value);
    }

    private void StageOrderEvents()
    {
        var rows = context.ChangeTracker
            .Entries<Order>()
            .Select(entry => entry.Entity)
            .SelectMany(order => order
                .DequeueEvents()
                .Cast<OrderEvent>()
                .Select(fact => OutboxRow.From(order, fact)))
            .ToArray();
        context.AddRange(rows);
    }

    private async Task<TResult> GuardAsync<T, TResult>(
        Func<Task<TResult>> run,
        Func<TransactionOutcome<T>.CommitOutcome, TResult> conflict
    )
    {
        if (context.Database.CurrentTransaction is not null)
            throw new InvalidOperationException("An aggregate operation requires its own transaction.");

        try
        {
            var result = await run();

            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            LogConcurrencyConflict();

            return conflict(new TransactionOutcome<T>.Conflicted());
        }
        catch (DbUpdateException exception) when (exception.IsExpectedUniqueViolation(context.Model))
        {
            LogDuplicate();

            return conflict(new TransactionOutcome<T>.Duplicated());
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task<IDbContextTransaction> BeginAsync(CancellationToken cancellationToken)
    {
        var transaction = await context.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);

        return transaction;
    }

    [LoggerMessage(LogLevel.Information, "Aggregate transaction conflicted with a concurrent update")]
    private partial void LogConcurrencyConflict();

    [LoggerMessage(LogLevel.Information, "Aggregate transaction violated a unique constraint")]
    private partial void LogDuplicate();
}
