using Billing.Application;
using Billing.Application.AccountEvents;
using Billing.Application.AccountEvents.ReceiveAccountDeleted;
using Billing.Application.Checkouts;
using Billing.Application.Receipts;
using Billing.Domain;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class AccountDeletionTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private static readonly AccountId Account = new(42);
    private static readonly DateTimeOffset OccurredAt = TestTime.Now;

    [Fact]
    public async Task Receive_NoPurchases_RecordsReceiptWithoutJob()
    {
        var result = await ReceiveAsync(new EventId(Guid.CreateVersion7()), Account, OccurredAt);

        Assert.False(result.IsFailure);
        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal(1, await db.Set<AccountDeletionReceipt>().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Set<AccountDeletionJob>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Receive_Purchase_ClosesBothReceiptReadsAndCreatesJob()
    {
        var order = Guid.CreateVersion7();
        await Postgres.SeedPurchaseAsync(order, Account.Value, OccurredAt);
        await Postgres.SeedPurchaseAsync(Guid.CreateVersion7(), 43, OccurredAt);

        await ReceiveAsync(new EventId(Guid.CreateVersion7()), Account, OccurredAt);

        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var reader = scope.ServiceProvider.GetRequiredService<IReceiptReader>();
        var token = TestContext.Current.CancellationToken;
        Assert.Empty(await reader.ListAsync(Account, null, 10, token));
        Assert.Null(await reader.FindAsync(Account, new OrderId(order), token));
        Assert.Single(await reader.ListAsync(new AccountId(43), null, 10, token));
        Assert.Equal(1, await db.Set<AccountDeletionJob>().CountAsync(token));
    }

    [Fact]
    public async Task Receive_RetryAndConflictingEvent_RecognizesOnlyExactRepeat()
    {
        var id = new EventId(Guid.CreateVersion7());
        var first = await ReceiveAsync(id, Account, OccurredAt);

        var repeat = await ReceiveAsync(id, Account, OccurredAt);
        var other = await ReceiveAsync(id, new AccountId(43), OccurredAt);
        var changed = await ReceiveAsync(id, Account, OccurredAt.AddSeconds(1));

        Assert.True(first.Match(value => value, _ => false));
        Assert.False(repeat.Match(value => value, _ => true));
        Assert.True(other.IsFailure);
        Assert.True(changed.IsFailure);
    }

    [Fact]
    public async Task Receive_TransactionRollsBack_DoesNotLeaveReceiptOrJob()
    {
        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        db.AddCheckout("rollback");
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var repository = scope.ServiceProvider.GetRequiredService<IAccountDeletionRepository>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var result = await uow.TryExecuteAsync<AccountDeletionResult>(async token =>
        {
            var recorded = await repository.RecordAsync(
                new EventId(Guid.CreateVersion7()),
                Account,
                OccurredAt,
                OccurredAt,
                token
            );
            await db.SaveChangesAsync(token);

            return TransactionStep<AccountDeletionResult>.RollbackStep.Create(recorded);
        }, TestContext.Current.CancellationToken);

        Assert.IsType<TransactionOutcome<AccountDeletionResult>.Refused>(result);
        Assert.Equal(0, await db.Set<AccountDeletionReceipt>().CountAsync(TestContext.Current.CancellationToken));
        Assert.Equal(0, await db.Set<AccountDeletionJob>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task LockActiveAccount_AfterDeletion_RejectsCheckout()
    {
        await ReceiveAsync(new EventId(Guid.CreateVersion7()), Account, OccurredAt);
        await using var scope = Postgres.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<ICheckoutRepository>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();

        var result = await uow.ExecuteAsync(
            token => repository.LockActiveAccountAsync(Account, token),
            TestContext.Current.CancellationToken
        );

        Assert.False(Assert.IsType<TransactionOutcome<bool>.Committed>(result).Value);
    }

    [Fact]
    public async Task Receive_ReservationCommitsFirst_CreatesJob()
    {
        var locked = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var checkouts = scope.ServiceProvider.GetRequiredService<ICheckoutRepository>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var token = TestContext.Current.CancellationToken;
        var reservation = uow.ExecuteAsync(async ct =>
        {
            var active = await checkouts.LockActiveAccountAsync(Account, ct);
            db.AddCheckout("race");
            locked.SetResult();
            await release.Task.WaitAsync(ct);

            return active;
        }, token);
        await locked.Task.WaitAsync(token);
        var deletion = ReceiveAsync(new EventId(Guid.CreateVersion7()), Account, OccurredAt);

        release.SetResult();
        await reservation;
        await deletion;

        await using var verify = Postgres.CreateScope();
        var saved = verify.ServiceProvider.GetRequiredService<BillingDbContext>();
        Assert.Equal(1, await saved.Set<AccountDeletionJob>().CountAsync(token));
    }

    [Fact]
    public async Task Receive_DeletionCommitsFirst_RejectsReservation()
    {
        var locked = new TaskCompletionSource();
        var release = new TaskCompletionSource();
        await using var scope = Postgres.CreateScope();
        var deletions = scope.ServiceProvider.GetRequiredService<IAccountDeletionRepository>();
        var uow = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var token = TestContext.Current.CancellationToken;
        var deletion = uow.ExecuteAsync(async ct =>
        {
            var recorded = await deletions.RecordAsync(
                new EventId(Guid.CreateVersion7()),
                Account,
                OccurredAt,
                OccurredAt,
                ct
            );
            locked.SetResult();
            await release.Task.WaitAsync(ct);

            return recorded;
        }, token);
        await locked.Task.WaitAsync(token);
        await using var other = Postgres.CreateScope();
        var checkouts = other.ServiceProvider.GetRequiredService<ICheckoutRepository>();
        var otherUow = other.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var reservation = otherUow.ExecuteAsync(ct => checkouts.LockActiveAccountAsync(Account, ct), token);

        release.SetResult();
        await deletion;
        var result = await reservation;

        Assert.False(Assert.IsType<TransactionOutcome<bool>.Committed>(result).Value);
    }

    private async Task<Result<bool>> ReceiveAsync(EventId id, AccountId account, DateTimeOffset occurredAt)
    {
        await using var scope = Postgres.CreateScope();
        var sender = scope.ServiceProvider.GetRequiredService<ISender>();
        var result = await sender.Send(
            new ReceiveAccountDeletedCommand(id, account, occurredAt),
            TestContext.Current.CancellationToken
        );

        return result;
    }
}
