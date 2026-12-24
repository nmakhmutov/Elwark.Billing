using System.Text.Json;
using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Integration.Tests.Infrastructure;

public sealed class JsonPersistenceTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Jsonb_EfRoundTrip_PreservesAttributesProviderEventAndBothPurchaseEvents()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = Postgres.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        var orderId = new OrderId(Guid.NewGuid());
        var completedId = new EventId(Guid.NewGuid());
        var reversedId = new EventId(Guid.NewGuid());
        var checkoutId = new CheckoutId(Guid.NewGuid());
        var accountId = new AccountId(42);
        var productId = new ProductId("fit");
        var sku = new SkuId("sku");
        var priceId = new PriceId(Guid.NewGuid());
        var providerId = new ProviderId("fake");
        var attributes = new[] { new BillingAttribute("product", "value") };
        var offered = new SkuAttributes([new SkuAttribute("seats", "3")]);
        var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero).AddMicroseconds(123);
        var reversedAt = now.AddSeconds(1);
        using var document = JsonDocument.Parse("{\"status\":\"completed\",\"amount_minor\":123}");

        var offer = Offer.Create(sku, productId, offered, now);
        db.Add(offer);
        var checkout = Checkout.Reserve(
            checkoutId,
            new CheckoutRequest(
                productId,
                accountId,
                new IdempotencyKey("idempotency"),
                sku,
                new Country("DE"),
                new ReturnUrl("https://example.test/return")
            ),
            new CheckoutQuote(
                priceId,
                new Money(123, new Currency("EUR")),
                offered,
                providerId,
                new ProviderItem("item")
            ),
            now.AddHours(1),
            now
        );
        db.Add(checkout);

        var order = db.Add(new OrderRow());
        order.Property(x => x.Id).CurrentValue = orderId;
        order.Property(x => x.CheckoutId).CurrentValue = checkoutId;
        order.Property(x => x.AccountId).CurrentValue = accountId;
        order.Property(x => x.ProductId).CurrentValue = productId;
        order.Property(x => x.Sku).CurrentValue = sku;
        order.Property(x => x.PriceId).CurrentValue = priceId;
        order.Property(x => x.Currency).CurrentValue = "EUR";
        order.Property(x => x.Attributes).CurrentValue = attributes;
        order.Property(x => x.ProviderId).CurrentValue = providerId;
        order.Property(x => x.ProviderItem).CurrentValue = "item";
        order.Property(x => x.CreatedAt).CurrentValue = now;
        order.Property(x => x.UpdatedAt).CurrentValue = now;

        var providerEvent = db.Add(new ProviderEventRow());
        providerEvent.Property(x => x.Id).CurrentValue = new EventId(Guid.NewGuid());
        providerEvent.Property(x => x.ProviderId).CurrentValue = providerId;
        providerEvent.Property(x => x.ProviderEventId).CurrentValue = "provider-event";
        providerEvent.Property(x => x.OrderId).CurrentValue = orderId;
        providerEvent.Property(x => x.Payload).CurrentValue = document.RootElement;
        providerEvent.Property(x => x.ReceivedAt).CurrentValue = now;

        db.Add(OutboxRow.From(productId, new PurchaseCompletedPayload(
            completedId,
            orderId,
            accountId,
            sku,
            attributes,
            123,
            "EUR",
            now
        ), now));

        db.Add(OutboxRow.From(productId, new PurchaseReversedPayload(
            reversedId,
            orderId,
            ReversalReason.Refund,
            reversedAt
        ), now));
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();

        var savedOffer = await db.Set<Offer>().SingleAsync(ct);
        var savedCheckout = await db.Set<Checkout>().SingleAsync(ct);
        var savedOrder = await db.Set<OrderRow>().SingleAsync(ct);
        var savedProviderEvent = await db.Set<ProviderEventRow>().SingleAsync(ct);
        var savedCompleted = await db.Set<OutboxRow>().SingleAsync(x => x.Id == completedId, ct);
        var savedReversed = await db.Set<OutboxRow>().SingleAsync(x => x.Id == reversedId, ct);
        var completedPayload = Assert.IsType<PurchaseCompletedPayload>(savedCompleted.Payload);
        var reversedPayload = Assert.IsType<PurchaseReversedPayload>(savedReversed.Payload);
        Assert.Equal(offered, savedOffer.Attributes);
        Assert.Equal(offered, savedCheckout.Attributes);
        Assert.Equal(attributes, savedOrder.Attributes);
        Assert.Equal("completed", savedProviderEvent.Payload.GetProperty("status").GetString());
        Assert.Equal(123, savedProviderEvent.Payload.GetProperty("amount_minor").GetInt32());
        Assert.Equal(savedCompleted.Id, savedCompleted.Payload.EventId);
        Assert.Equal(now, savedCompleted.OccurredAt);
        Assert.Equal(now, savedCompleted.Payload.OccurredAt);
        Assert.Equal(savedCompleted.OrderId, completedPayload.OrderId);
        Assert.Equal(accountId, completedPayload.AccountId);
        Assert.Equal(sku, completedPayload.Sku);
        Assert.Equal(attributes, completedPayload.Attributes);
        Assert.Equal(123, completedPayload.AmountMinor);
        Assert.Equal("EUR", completedPayload.Currency);
        Assert.Equal(savedReversed.Id, savedReversed.Payload.EventId);
        Assert.Equal(reversedAt, savedReversed.OccurredAt);
        Assert.Equal(reversedAt, savedReversed.Payload.OccurredAt);
        Assert.Equal(savedReversed.OrderId, reversedPayload.OrderId);
        Assert.Equal(ReversalReason.Refund, reversedPayload.Reason);

        await db.Database.OpenConnectionAsync(ct);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = "SELECT payload->>'$type' FROM outbox ORDER BY event_type";
        await using var reader = await command.ExecuteReaderAsync(ct);
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal("purchase_completed", reader.GetString(0));
        Assert.Equal(savedCompleted.EventType, reader.GetString(0));
        Assert.True(await reader.ReadAsync(ct));
        Assert.Equal("purchase_reversed", reader.GetString(0));
        Assert.Equal(savedReversed.EventType, reader.GetString(0));
        Assert.False(await reader.ReadAsync(ct));
    }
}
