using Billing.Application;
using Billing.Application.Delivery;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Payments;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Events;
using EventId = Billing.Domain.EventId;

namespace Billing.Integration.Tests.Delivery;

public abstract class DeliveryTest(PostgresFixture postgres) : PaymentTest(postgres)
{
    private protected const string ClientSecret = "product-delivery-client-secret";
    private protected const string TokenEndpointAddress = "https://identity.example.test/connect/token";
    private protected const string FolioScope = "folio.billing-events.receive";
    private protected const string FitScope = "fit.billing-events.receive";
    private protected const long Buyer = 987654321987;

    private protected static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    private const string TokenClientName = "BillingProductMachineTokens";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private protected ProductServer Folio { get; private set; } = null!;

    private protected ProductServer Fit { get; private set; } = null!;

    private protected ProductTokenEndpoint Tokens { get; } = new();

    public override async ValueTask InitializeAsync()
    {
        Folio = await ProductServer.StartAsync();
        Fit = await ProductServer.StartAsync();
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Folio.DisposeAsync();
        await Fit.DisposeAsync();
    }

    private protected override Dictionary<string, string?> Settings()
    {
        var settings = base.Settings();
        settings["Billing:Products:0:EventsEndpoint"] = Folio.Address;
        settings["Billing:Products:0:EventsScope"] = FolioScope;
        settings["Billing:Products:1:EventsEndpoint"] = Fit.Address;
        settings["Billing:Products:1:EventsScope"] = FitScope;
        settings["MachineTokens:Endpoint"] = TokenEndpointAddress;
        settings["MachineTokens:ClientSecret"] = ClientSecret;

        return settings;
    }

    private protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.AddHttpClient(TokenClientName)
            .ConfigurePrimaryHttpMessageHandler(() => Tokens);
    }

    private protected Task<DeliverBillingEventsResponse> RunAsync() =>
        Host.DeliverBillingEventsAsync(TestTokens.Maintenance());

    private protected async Task<IReadOnlyList<EventId>> SeedCompletedAsync(string product, int count)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var checkout = context.AddCheckout($"seed-{Guid.CreateVersion7():N}", product);
        var ids = Enumerable.Range(0, count)
            .Select(_ => AddOrder(context, checkout))
            .Select(order => AddCompleted(context, order))
            .ToArray();
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return ids;
    }

    private protected async Task<(EventId Completed, EventId Reversed)> SeedPurchaseAndReversalAsync(
        string product = TestProducts.Folio,
        ReversalReason reason = ReversalReason.Refund
    )
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var checkout = context.AddCheckout($"seed-{Guid.CreateVersion7():N}", product);
        var order = AddOrder(context, checkout);
        var completed = AddCompleted(context, order);
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
        var payload = new PurchaseReversedPayload(EventId.New(), order.Id, reason, Clock.GetUtcNow());
        context.Add(OutboxRow.From(order.ProductId, payload, Clock.GetUtcNow()));
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);

        return (completed, payload.EventId);
    }

    private protected async Task<IReadOnlyList<OutboxRow>> RowsAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        return await context.Set<OutboxRow>()
            .AsNoTracking()
            .OrderBy(row => row.Sequence)
            .ToListAsync(TestContext.Current.CancellationToken);
    }

    private protected Task CorruptAsync(EventId id, string assignment) =>
        ExecuteAsync($"UPDATE outbox SET {assignment} WHERE id = '{id.Value}'");

    private protected IReadOnlyList<string> Logged(LogEventLevel level) =>
        Host.Log.Events
            .Where(entry => entry.Level == level)
            .Select(entry => entry.RenderMessage())
            .ToArray();

    private protected async Task WaitForRowsAsync(int count)
    {
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        bound.CancelAfter(Patience);
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        while (await context.Set<OutboxRow>().CountAsync(bound.Token) != count)
            await Task.Delay(PollInterval, bound.Token);
    }

    private protected async Task SetAttemptsAsync(int attempts)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Set<OutboxRow>()
            .ExecuteUpdateAsync(
                set => set.SetProperty(row => row.Attempts, attempts),
                TestContext.Current.CancellationToken
            );
    }

    private protected async Task<T> InTransactionAsync<T>(
        Func<IOutboxRepository, CancellationToken, Task<T>> action
    )
    {
        await using var scope = Host.CreateScope();
        var outbox = scope.ServiceProvider.GetRequiredService<IOutboxRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var outcome = await unitOfWork.ExecuteAsync(
            token => action(outbox, token),
            TestContext.Current.CancellationToken
        );

        return Assert.IsType<TransactionOutcome<T>.Committed>(outcome).Value;
    }

    private static Order AddOrder(BillingDbContext context, Domain.Checkouts.Checkout checkout)
    {
        var order = Order.Open(
            new OrderId(Guid.CreateVersion7()),
            checkout,
            new ProviderOrderId($"seed-{Guid.CreateVersion7():N}"),
            TestTime.Now
        );
        context.Add(order);

        return order;
    }

    private EventId AddCompleted(BillingDbContext context, Order order)
    {
        var payload = new PurchaseCompletedPayload(
            EventId.New(),
            order.Id,
            new AccountId(Buyer),
            order.Sku,
            [new BillingAttribute("seats", "3"), new BillingAttribute("tier", "pro")],
            order.Price.MinorUnits,
            order.Price.Currency.ToString(),
            Clock.GetUtcNow()
        );
        context.Add(OutboxRow.From(order.ProductId, payload, Clock.GetUtcNow()));

        return payload.EventId;
    }
}
