using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.Maintenance.V1;
using Elwark.Contracts.Billing.V1;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainCheckoutId = Billing.Domain.CheckoutId;

namespace Billing.Integration.Tests.Payments;

public abstract class PaymentTest(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private protected const string Secret = "integration-webhook-secret-0123456789";
    private protected const string ProviderOrder = "order-1";
    private protected const string Item = CatalogSeeding.Sku + "-fake";
    private protected const string WebhookPath = "/webhooks/fake";

    private const string AntiforgeryField = "__RequestVerificationToken";

    private protected override Dictionary<string, string?> Settings()
    {
        var settings = base.Settings();
        settings["Billing:Providers:Fake:WebhookSecret"] = Secret;

        return settings;
    }

    private protected async Task<DomainCheckoutId> OpenAsync(string key = Key)
    {
        var session = await CreateAsync(CheckoutRequest(key: key));

        return Elwark.Contracts.Billing.V1.CheckoutId.ToDomain(session.CheckoutId);
    }

    private protected static string Event(
        string type,
        DomainCheckoutId? checkout,
        string id,
        string order = ProviderOrder,
        long amount = CatalogSeeding.BasePrice,
        string currency = "EUR",
        string item = Item
    ) =>
        JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["id"] = id,
            ["type"] = type,
            ["order_id"] = order,
            ["checkout_id"] = checkout?.Value,
            ["item_id"] = item,
            ["amount_minor"] = amount,
            ["currency"] = currency
        });

    private protected static string Paid(DomainCheckoutId checkout, string id = "paid-1") =>
        Event("paid", checkout, id);

    private protected static string Declined(DomainCheckoutId checkout, string id = "declined-1") =>
        Event("declined", checkout, id);

    private protected static string Refunded(DomainCheckoutId? checkout, string id = "refunded-1") =>
        Event("refunded", checkout, id);

    private protected static string Sign(string body, string timestamp, string secret = Secret) =>
        Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"{timestamp}.{body}"))
        );

    private protected HttpRequestMessage Delivery(string body, string secret = Secret, TimeSpan age = default)
    {
        var timestamp = (Clock.GetUtcNow() - age).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
        var request = new HttpRequestMessage(HttpMethod.Post, WebhookPath)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        request.Headers.Add("Fake-Timestamp", timestamp);
        request.Headers.Add("Fake-Signature", Sign(body, timestamp, secret));

        return request;
    }

    private protected async Task<HttpStatusCode> DeliverAsync(string body)
    {
        using var response = await Host.SendPublicAsync(Delivery(body));

        return response.StatusCode;
    }

    private protected Task<ProcessProviderEventsResponse> ProcessAsync() =>
        Host.ProcessProviderEventsAsync(TestTokens.Maintenance());

    private protected async Task MakeDueAsync(int failures)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var now = Clock.GetUtcNow();
        await context.Set<ProviderEventRow>()
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(row => row.Attempts, failures)
                    .SetProperty(row => row.NextAttemptAt, now),
                TestContext.Current.CancellationToken
            );
    }

    private protected async Task<IReadOnlyList<Order>> OrdersAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var orders = await context.Set<Order>()
            .AsNoTracking()
            .ToListAsync(TestContext.Current.CancellationToken);

        return orders;
    }

    private protected async Task<IReadOnlyList<ProviderEventRow>> EventsAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var events = await context.Set<ProviderEventRow>()
            .AsNoTracking()
            .OrderBy(row => row.ReceivedAt)
            .ThenBy(row => row.Id)
            .ToListAsync(TestContext.Current.CancellationToken);

        return events;
    }

    private protected async Task<ProviderEventRow> EventAsync(string id)
    {
        var events = await EventsAsync();

        return events.Single(row => row.ProviderEventId.Value == id);
    }

    private protected async Task<IReadOnlyList<string>> OutboxAsync()
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();

        var types = await context.Set<OutboxRow>()
            .AsNoTracking()
            .OrderBy(row => row.Sequence)
            .Select(row => row.EventType)
            .ToListAsync(TestContext.Current.CancellationToken);

        return types;
    }

    private protected async Task<DomainCheckout> StoredCheckoutAsync(DomainCheckoutId id)
    {
        var checkouts = await Postgres.ReadCheckoutsAsync();

        return checkouts.Single(checkout => checkout.Id == id);
    }

    private protected Task<BlockingTransaction> HoldOrderAsync(string order = ProviderOrder) =>
        BlockingTransaction.StartAsync(
            Postgres,
            (context, token) => context.Database.LockAdvisoryAsync(
                AdvisoryLockKey.ForOrder(PaymentProvider.Fake, new ProviderOrderId(order)),
                token
            )
        );

    private protected Task<BlockingTransaction> HoldCheckoutsAsync() =>
        BlockingTransaction.StartAsync(
            Postgres,
            async (context, token) => await context.Set<DomainCheckout>()
                .ForUpdate()
                .ToListAsync(token)
        );

    private protected async Task<IAsyncDisposable> BreakOutboxAsync()
    {
        await Postgres.ArrangeAsync("ALTER TABLE outbox ADD CONSTRAINT test_block CHECK (false) NOT VALID");

        return new Repair(this);
    }

    private protected async Task<HttpResponseMessage> ActAsync(DomainCheckoutId checkout, string operation)
    {
        using var page = await Host.GetPublicAsync($"/fake-checkout/{await FreshPageAsync()}");
        var html = await page.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var token = Regex.Match(html, $"name=\"{AntiforgeryField}\" type=\"hidden\" value=\"([^\"]+)\"")
            .Groups[1]
            .Value;
        var request = new HttpRequestMessage(HttpMethod.Post, $"/fake-checkout/{checkout}/{operation}")
        {
            Content = new FormUrlEncodedContent([new(AntiforgeryField, token)])
        };

        var response = await Host.SendPublicAsync(request);

        return response;
    }

    private async Task<DomainCheckoutId> FreshPageAsync() =>
        await OpenAsync($"token-{Guid.CreateVersion7():N}");

    private protected async Task ExecuteAsync(string sql)
    {
        await using var scope = Postgres.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await context.Database.ExecuteSqlRawAsync(sql, CancellationToken.None);
    }

    private sealed class Repair(PaymentTest test) : IAsyncDisposable
    {
        private bool _repaired;

        public async ValueTask DisposeAsync()
        {
            if (_repaired)
                return;

            _repaired = true;
            await test.Postgres.ArrangeAsync("ALTER TABLE outbox DROP CONSTRAINT test_block");
        }
    }
}
