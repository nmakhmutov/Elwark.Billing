using System.Net;
using System.Text;
using Billing.Application.Payments;
using Billing.Domain;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainCheckoutId = Billing.Domain.CheckoutId;
using DomainStatus = Billing.Domain.Checkouts.CheckoutStatus;

namespace Billing.Integration.Tests.Payments;

public sealed class PaymentWebhookTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private const int OversizedBytes = 131_073;

    [Fact]
    public async Task Webhook_InvalidSignature_RejectsBeforeParsingBody()
    {
        using var request = Delivery("not json", "another-secret-of-sufficient-length-000");

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task Webhook_StaleTimestamp_ReturnsUnauthorized()
    {
        using var request = Delivery(Refunded(null), age: TimeSpan.FromMinutes(6));

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task Webhook_FutureTimestamp_ReturnsUnauthorized()
    {
        using var request = Delivery(Refunded(null), age: TimeSpan.FromMinutes(-6));

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Theory]
    [InlineData("Fake-Timestamp")]
    [InlineData("Fake-Signature")]
    public async Task Webhook_MissingHeader_ReturnsUnauthorized(string header)
    {
        using var request = Delivery(Refunded(null));
        request.Headers.Remove(header);

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Theory]
    [InlineData("zz", 32)]
    [InlineData("ab", 33)]
    public async Task Webhook_UndecodableOrOverLongSignature_ReturnsUnauthorized(string pair, int pairs)
    {
        using var request = Delivery(Refunded(null));
        request.Headers.Remove("Fake-Signature");
        request.Headers.Add("Fake-Signature", string.Concat(Enumerable.Repeat(pair, pairs)));

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task Webhook_ValidSignatureWithExtraCharacters_ReturnsUnauthorized()
    {
        using var request = Delivery(Refunded(null));
        var signature = request.Headers.GetValues("Fake-Signature").Single();
        request.Headers.Remove("Fake-Signature");
        request.Headers.Add("Fake-Signature", signature + "00");

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task Webhook_OversizedBody_ReturnsPayloadTooLarge()
    {
        using var request = Delivery(new string('a', OversizedBytes));

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_OversizedChunkedBody_ReturnsPayloadTooLarge()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, WebhookPath)
        {
            Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(new string('a', OversizedBytes))))
        };
        request.Headers.TransferEncodingChunked = true;

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_UnknownProvider_ReturnsNotFound()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/unknown");

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_MalformedVerifiedEvent_KeepsEventIdAvailable()
    {
        var checkout = await OpenAsync();
        var rejected = await DeliverAsync(Event("paid", checkout, "paid-1", amount: 0));

        var accepted = await DeliverAsync(Paid(checkout));

        Assert.Equal(HttpStatusCode.BadRequest, rejected);
        Assert.Equal(HttpStatusCode.OK, accepted);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Fact]
    public async Task Webhook_PaymentForCheckout_UsesCheckoutAccount()
    {
        var checkout = await OpenAsync();

        var status = await DeliverAsync(Paid(checkout));

        Assert.Equal(HttpStatusCode.OK, status);
        var order = Assert.Single(await OrdersAsync());
        Assert.Equal(new AccountId(Account), order.AccountId);
        Assert.Equal(new SkuId(CatalogSeeding.Sku), order.Sku);
        Assert.Equal(CatalogSeeding.BasePrice, order.Price.MinorUnits);
        Assert.Equal(new ProviderOrderId(ProviderOrder), order.ProviderOrderId);
        Assert.Equal(DomainStatus.Completed, (await StoredCheckoutAsync(checkout)).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_RedeliveredEvent_DoesNotDuplicateOrder()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        var status = await DeliverAsync(Paid(checkout));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Single(await OrdersAsync());
        Assert.Single(await EventsAsync());
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_ConcurrentDeliveryOfOneEvent_AnswersWithoutWaitingAndCreatesOneOrder()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldOrderAsync();
        var first = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);

        var second = await DeliverAsync(Paid(checkout));
        await blocker.CommitAsync();

        Assert.Equal(HttpStatusCode.OK, second);
        Assert.Equal(HttpStatusCode.OK, await first);
        Assert.Single(await OrdersAsync());
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_LockedOrder_DefersEventWithoutLoss()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldOrderAsync();
        var pending = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);

        Clock.Advance(TimeSpan.FromSeconds(5));
        var status = await pending;

        Assert.Equal(HttpStatusCode.OK, status);
        var deferred = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Pending, deferred.Status);
        Assert.Equal(1, deferred.Attempts);
        Assert.Empty(await OrdersAsync());
    }

    [Fact]
    public async Task Webhook_PaymentFromStaleCheckoutAttempt_IsNotFulfilled()
    {
        var stale = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);
        await OpenAsync();

        var status = await DeliverAsync(Paid(stale));

        Assert.Equal(HttpStatusCode.OK, status);
        var recorded = Assert.Single(await EventsAsync());
        Assert.Equal(ProviderEventStatus.Review, recorded.Status);
        Assert.Equal(ReviewReason.StaleAttempt, recorded.ReviewReason);
        Assert.Empty(await OrdersAsync());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_PaymentAfterExpiry_IsFulfilled()
    {
        var checkout = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);

        await DeliverAsync(Paid(checkout));

        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
    }

    [Theory]
    [InlineData(CatalogSeeding.BasePrice + 1, "EUR", Item)]
    [InlineData(CatalogSeeding.BasePrice, "USD", Item)]
    [InlineData(CatalogSeeding.BasePrice, "EUR", "another-item")]
    public async Task Webhook_PaymentNotMatchingTheQuote_IsSetAside(long amount, string currency, string item)
    {
        var checkout = await OpenAsync();
        var body = Event("paid", checkout, "paid-1", amount: amount, currency: currency, item: item);

        await DeliverAsync(body);

        Assert.Equal(ReviewReason.QuoteMismatch, Assert.Single(await EventsAsync()).ReviewReason);
        Assert.Empty(await OrdersAsync());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_SecondPaymentForCheckout_IsSetAside()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Paid(checkout));

        await DeliverAsync(Event("paid", checkout, "paid-2", "order-2"));

        Assert.Equal(ReviewReason.SecondPayment, (await EventAsync("paid-2")).ReviewReason);
        Assert.Single(await OrdersAsync());
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_PaymentForUnknownCheckout_IsSetAside()
    {
        var body = Paid(new DomainCheckoutId(Guid.CreateVersion7()));

        await DeliverAsync(body);

        Assert.Equal(ReviewReason.UnknownCheckout, Assert.Single(await EventsAsync()).ReviewReason);
        Assert.Empty(await OrdersAsync());
    }

    [Fact]
    public async Task Webhook_Decline_FailsTheCheckoutWithoutOutboxEvents()
    {
        var checkout = await OpenAsync();

        await DeliverAsync(Declined(checkout));

        Assert.Equal(DomainStatus.Failed, (await StoredCheckoutAsync(checkout)).Status);
        Assert.Equal(OrderStatus.Declined, Assert.Single(await OrdersAsync()).Status);
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_PaymentAfterDecline_IsFulfilled()
    {
        var checkout = await OpenAsync();
        await DeliverAsync(Declined(checkout));

        await DeliverAsync(Paid(checkout));

        Assert.Equal(DomainStatus.Completed, (await StoredCheckoutAsync(checkout)).Status);
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task Webhook_DeliveriesOfEveryKind_NeverLogSecretSignatureOrBody()
    {
        var checkout = await OpenAsync();
        using var paid = Delivery(Event("paid", checkout, "private-paid", item: "private-item"));
        using var declined = Delivery(Event("declined", checkout, "private-declined", "private-order"));
        using var refunded = Delivery(Event("refunded", checkout, "private-refunded", "private-order"));
        using var chargeback = Delivery(Event("chargeback", null, "private-chargeback", "private-order"));
        HttpRequestMessage[] requests = [paid, declined, refunded, chargeback];
        var signatures = requests
            .Select(request => request.Headers.GetValues("Fake-Signature").Single())
            .ToArray();

        HttpResponseMessage[] responses =
        [
            await Host.SendPublicAsync(paid),
            await Host.SendPublicAsync(declined),
            await Host.SendPublicAsync(refunded),
            await Host.SendPublicAsync(chargeback)
        ];

        var log = string.Join(
            '\n',
            Host.Log.Events.Select(entry => entry.RenderMessage() + string.Join(' ', entry.Properties.Values))
        );
        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(requests.Length, (await EventsAsync()).Count);
        Assert.Contains("requires review", log, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, log, StringComparison.Ordinal);
        Assert.All(signatures, signature => Assert.DoesNotContain(signature, log, StringComparison.Ordinal));
        Assert.DoesNotContain("private-", log, StringComparison.Ordinal);
    }
}
