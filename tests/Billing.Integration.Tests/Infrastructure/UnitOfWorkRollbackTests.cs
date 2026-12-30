using System.Collections.Concurrent;
using System.Data.Common;
using Billing.Application;
using Billing.Application.Delivery;
using Billing.Domain;
using Billing.Domain.Offers;
using Billing.Infrastructure;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using EventId = Microsoft.Extensions.Logging.EventId;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class UnitOfWorkRollbackTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string OriginalProduct = "fit";
    private const string ChangedProduct = "sensitive-value-canary";
    private const string IdempotencyKey = "request";
    private const int SinglePooledConnection = 1;
    private const int PoolWaitSeconds = 5;
    private const int TerminationWaitMilliseconds = 5000;
    private const int Value = 7;

    private static readonly SkuId Sku = new("sku");

    private readonly CapturingLogs _logs = new();

    private static CancellationToken CancellationToken =>
        TestContext.Current.CancellationToken;

    [Fact]
    public async Task ExecuteAsync_CancelledAfterSavedWrite_RollsBackAndReturnsTheConnection()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        using var source = new CancellationTokenSource();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var backend = 0;

        var act = () => services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            async token =>
            {
                backend = await BackendAsync(services, token);
                await RenameAsync(services, token);
                await source.CancelAsync();
                token.ThrowIfCancellationRequested();

                return Value;
            },
            source.Token
        );

        await Assert.ThrowsAnyAsync<OperationCanceledException>(act);
        await AssertUnchangedAndUnlockedAsync();
        Assert.Equal(backend, await PooledBackendAsync(host));
    }

    [Fact]
    public async Task TryExecuteAsync_RefusedAfterCancellation_ReturnsRefused()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        using var source = new CancellationTokenSource();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var backend = 0;

        var outcome = await services.GetRequiredService<IUnitOfWork>().TryExecuteAsync<int>(
            async token =>
            {
                backend = await BackendAsync(services, token);
                await RenameAsync(services, token);
                await source.CancelAsync();

                return TransactionStep<int>.RollbackStep.Create(Value);
            },
            source.Token
        );

        Assert.Equal(TransactionOutcome<int>.Refused.Create(Value), outcome);
        await AssertUnchangedAndUnlockedAsync();
        Assert.Equal(backend, await PooledBackendAsync(host));
    }

    [Fact]
    public async Task ExecuteAsync_VersionConflictAfterCancellation_ReturnsConflicted()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        using var source = new CancellationTokenSource();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<BillingDbContext>();
        context.SaveChangesFailed += (_, _) => source.Cancel();

        var outcome = await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            async token =>
            {
                var offer = await context.Set<Offer>().SingleAsync(token);
                await TouchAsync(token);
                context.Entry(offer).Property(x => x.ProductId).CurrentValue = new ProductId(ChangedProduct);

                return Value;
            },
            source.Token
        );

        Assert.IsType<TransactionOutcome<int>.Conflicted>(outcome);
        Assert.True(source.IsCancellationRequested);
        await AssertUnchangedAndUnlockedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_UniqueConflictAfterCancellation_ReturnsDuplicated()
    {
        await SeedOfferAsync();
        await SeedCheckoutAsync();
        using var host = CreateHost();
        using var source = new CancellationTokenSource();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var context = services.GetRequiredService<BillingDbContext>();
        context.SaveChangesFailed += (_, _) => source.Cancel();

        var outcome = await services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            _ =>
            {
                context.AddCheckout(IdempotencyKey);

                return Task.FromResult(Value);
            },
            source.Token
        );

        Assert.IsType<TransactionOutcome<int>.Duplicated>(outcome);
        Assert.True(source.IsCancellationRequested);
        await AssertUnchangedAndUnlockedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_ActionThrows_PropagatesTheSameException()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var failure = new InvalidOperationException(ChangedProduct);

        var act = () => services.GetRequiredService<IUnitOfWork>().ExecuteAsync<int>(
            async token =>
            {
                await RenameAsync(services, token);

                throw failure;
            },
            CancellationToken
        );

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(act));
        await AssertUnchangedAndUnlockedAsync();
    }

    [Fact]
    public async Task TryExecuteAsync_RollbackFailsOnRefusal_ReturnsRefusedAndLogsASafeWarning()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var outcome = await services.GetRequiredService<IUnitOfWork>().TryExecuteAsync<int>(
            async token =>
            {
                await RenameAsync(services, token);
                await TerminateAsync(services, token);

                return TransactionStep<int>.RollbackStep.Create(Value);
            },
            CancellationToken
        );

        Assert.Equal(TransactionOutcome<int>.Refused.Create(Value), outcome);
        AssertSafeWarning();
        await AssertUnchangedAndUnlockedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_RollbackFailsAfterException_PropagatesItAndLogsASafeWarning()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var failure = new InvalidOperationException(ChangedProduct);

        var act = () => services.GetRequiredService<IUnitOfWork>().ExecuteAsync<int>(
            async token =>
            {
                await RenameAsync(services, token);
                await TerminateAsync(services, token);

                throw failure;
            },
            CancellationToken
        );

        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(act));
        AssertSafeWarning();
        await AssertUnchangedAndUnlockedAsync();
    }

    [Fact]
    public async Task ExecuteAsync_CommitFails_PropagatesOnceWithoutRetry()
    {
        await SeedOfferAsync();
        using var host = CreateHost();
        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var runs = 0;

        var act = () => services.GetRequiredService<IUnitOfWork>().ExecuteAsync(
            async token =>
            {
                runs++;
                await RenameAsync(services, token);
                await TerminateAsync(services, token);

                return Value;
            },
            CancellationToken
        );

        await Assert.ThrowsAnyAsync<DbException>(act);
        Assert.Equal(1, runs);
        Assert.DoesNotContain(_logs.Entries, entry => entry.Level >= LogLevel.Warning);
        await AssertUnchangedAndUnlockedAsync();
    }

    private IHost CreateHost()
    {
        var connectionString = new NpgsqlConnectionStringBuilder(Postgres.ConnectionString)
        {
            Pooling = true,
            MaxPoolSize = SinglePooledConnection,
            Timeout = PoolWaitSeconds
        }.ConnectionString;
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = Environments.Development
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PostgresConnectionSettings.ConnectionStringKey] = connectionString
        });
        builder.Logging.AddProvider(_logs);
        builder.Services.AddBillingApplication();
        builder.AddBillingInfrastructure();
        builder.Services.AddSingleton<IBillingEventSender, UnusedEventSender>();

        return builder.Build();
    }

    private async Task SeedOfferAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.AddOffer(Sku);
        await context.SaveChangesAsync(CancellationToken);
    }

    private async Task SeedCheckoutAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        context.AddCheckout(IdempotencyKey);
        await context.SaveChangesAsync(CancellationToken);
    }

    private async Task TouchAsync(CancellationToken token)
    {
        await using var scope = Postgres.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BillingDbContext>()
            .Set<Offer>()
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.Active, true), token);
    }

    private static async Task RenameAsync(IServiceProvider services, CancellationToken token)
    {
        var context = services.GetRequiredService<BillingDbContext>();
        var offer = await context.Set<Offer>().SingleAsync(token);
        context.Entry(offer).Property(x => x.ProductId).CurrentValue = new ProductId(ChangedProduct);
        await context.SaveChangesAsync(token);
    }

    private static async Task<int> BackendAsync(IServiceProvider services, CancellationToken token)
    {
        var result = await services.GetRequiredService<BillingDbContext>()
            .Database
            .SqlQuery<int>($"SELECT pg_backend_pid() AS \"Value\"")
            .SingleAsync(token);

        return result;
    }

    private static async Task<int> PooledBackendAsync(IHost host)
    {
        await using var scope = host.Services.CreateAsyncScope();

        var backend = await BackendAsync(scope.ServiceProvider, CancellationToken);

        return backend;
    }

    private async Task TerminateAsync(IServiceProvider services, CancellationToken token)
    {
        var backend = await BackendAsync(services, token);
        await Postgres.ArrangeAsync($"SELECT pg_terminate_backend({backend}, {TerminationWaitMilliseconds})");
    }

    private async Task AssertUnchangedAndUnlockedAsync()
    {
        await using var connection = new NpgsqlConnection(Postgres.ConnectionString);
        await connection.OpenAsync(CancellationToken);
        await using var command = new NpgsqlCommand(
            "SELECT product_id FROM offers WHERE sku = $1 FOR UPDATE NOWAIT",
            connection
        );
        command.Parameters.Add(new NpgsqlParameter<string> { TypedValue = Sku.Value });
        Assert.Equal(OriginalProduct, await command.ExecuteScalarAsync(CancellationToken));
    }

    private void AssertSafeWarning()
    {
        var warning = Assert.Single(_logs.Entries, entry => entry.Level >= LogLevel.Warning);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains(nameof(Exception), warning.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(ChangedProduct, warning.Message, StringComparison.Ordinal);
        Assert.Null(warning.Exception);
    }

    private sealed class CapturingLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) =>
            categoryName == typeof(UnitOfWork).FullName ? this : NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull =>
            null;

        public bool IsEnabled(LogLevel logLevel) =>
            true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter
        ) =>
            Entries.Enqueue((logLevel, formatter(state, exception), exception));

        public void Dispose()
        {
        }
    }
}
