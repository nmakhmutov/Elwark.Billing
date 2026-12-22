using System.Text.Json;
using Billing.Domain;
using Billing.Infrastructure;
using Billing.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Billing.Api.Tests;

public sealed class JsonPersistenceTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Jsonb_EfRoundTrip_PreservesAttributesProviderEventAndBothPurchaseEvents()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var provider = new ServiceCollection()
            .AddBillingInfrastructure(postgres.ConnectionString)
            .BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await db.Database.MigrateAsync(ct);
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
        var now = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero).AddMicroseconds(123);
        var reversedAt = now.AddSeconds(1);
        using var document = JsonDocument.Parse("{\"status\":\"completed\",\"amount_minor\":123}");

        var offer = db.Add(new OfferRow());
        offer.Property(x => x.Sku).CurrentValue = sku;
        offer.Property(x => x.ProductId).CurrentValue = productId;
        offer.Property(x => x.Attributes).CurrentValue = attributes;
        offer.Property(x => x.UpdatedAt).CurrentValue = now;

        var checkout = db.Add(new CheckoutRow());
        checkout.Property(x => x.Id).CurrentValue = checkoutId;
        checkout.Property(x => x.AccountId).CurrentValue = accountId;
        checkout.Property(x => x.ProductId).CurrentValue = productId;
        checkout.Property(x => x.IdempotencyKey).CurrentValue = "idempotency";
        checkout.Property(x => x.Sku).CurrentValue = sku;
        checkout.Property(x => x.PriceId).CurrentValue = priceId;
        checkout.Property(x => x.Currency).CurrentValue = "EUR";
        checkout.Property(x => x.Attributes).CurrentValue = attributes;
        checkout.Property(x => x.ProviderId).CurrentValue = providerId;
        checkout.Property(x => x.ProviderItem).CurrentValue = "item";
        checkout.Property(x => x.ReturnUrl).CurrentValue = "https://example.test/return";
        checkout.Property(x => x.CreatedAt).CurrentValue = now;
        checkout.Property(x => x.ExpiresAt).CurrentValue = now.AddHours(1);
        checkout.Property(x => x.UpdatedAt).CurrentValue = now;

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

        var savedOffer = await db.Set<OfferRow>().SingleAsync(ct);
        var savedCheckout = await db.Set<CheckoutRow>().SingleAsync(ct);
        var savedOrder = await db.Set<OrderRow>().SingleAsync(ct);
        var savedProviderEvent = await db.Set<ProviderEventRow>().SingleAsync(ct);
        var savedCompleted = await db.Set<OutboxRow>().SingleAsync(x => x.Id == completedId, ct);
        var savedReversed = await db.Set<OutboxRow>().SingleAsync(x => x.Id == reversedId, ct);
        var completedPayload = Assert.IsType<PurchaseCompletedPayload>(savedCompleted.Payload);
        var reversedPayload = Assert.IsType<PurchaseReversedPayload>(savedReversed.Payload);
        Assert.Equal(attributes, savedOffer.Attributes);
        Assert.Equal(attributes, savedCheckout.Attributes);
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
