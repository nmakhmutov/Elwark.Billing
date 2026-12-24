using System.Net;
using Billing.Domain.Orders;
using Billing.Integration.Tests.Support;
using Grpc.Core;
using DomainCheckout = Billing.Domain.Checkouts.Checkout;
using DomainCheckoutId = Billing.Domain.CheckoutId;
using WireStatus = Elwark.Contracts.Billing.V1.CheckoutStatus;

namespace Billing.Integration.Tests.Payments;

public sealed class FakePaymentActionTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    [Fact]
    public async Task FakeAction_Pay_ProducesPurchaseCompletedThroughSamePipeline()
    {
        var checkout = await OpenAsync();

        using var response = await ActAsync(checkout, "pay");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(ReturnUrl, response.Headers.Location!.AbsoluteUri);
        Assert.Single(await EventsAsync());
        Assert.Equal(OrderStatus.Paid, Assert.Single(await OrdersAsync()).Status);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
        Assert.Equal(WireStatus.Completed, await StatusAsync(checkout));
    }

    [Fact]
    public async Task FakeAction_Decline_ProducesNoPurchaseCompleted()
    {
        var checkout = await OpenAsync();

        using var response = await ActAsync(checkout, "decline");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Empty(await OutboxAsync());
        Assert.Equal(WireStatus.Failed, await StatusAsync(checkout));
    }

    [Fact]
    public async Task FakeAction_PayAfterDecline_CompletesTheCheckout()
    {
        var checkout = await OpenAsync();
        using var declined = await ActAsync(checkout, "decline");

        using var response = await ActAsync(checkout, "pay");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(["purchase_completed"], await OutboxAsync());
    }

    [Fact]
    public async Task CreateCheckout_DeclinedKeyWithinTheWindow_ReturnsFailedPrecondition()
    {
        var checkout = await OpenAsync();
        using var declined = await ActAsync(checkout, "decline");

        var error = await Assert.ThrowsAsync<RpcException>(() => CreateAsync());

        Assert.Equal(StatusCode.FailedPrecondition, error.StatusCode);
    }

    [Fact]
    public async Task FakeAction_RefundAfterPay_ProducesPurchaseReversed()
    {
        var checkout = await OpenAsync();
        using var paid = await ActAsync(checkout, "pay");

        using var response = await ActAsync(checkout, "refund");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(["purchase_completed", "purchase_reversed"], await OutboxAsync());
    }

    [Fact]
    public async Task FakeAction_RefundBeforePay_IsRejected()
    {
        var checkout = await OpenAsync();

        using var response = await ActAsync(checkout, "refund");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task FakeAction_RefundOfARefundedCheckout_IsRejected()
    {
        var checkout = await OpenAsync();
        using var paid = await ActAsync(checkout, "pay");
        using var refunded = await ActAsync(checkout, "refund");

        using var response = await ActAsync(checkout, "refund");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(2, (await EventsAsync()).Count);
    }

    [Fact]
    public async Task FakeAction_PayAfterExpiry_IsRejected()
    {
        var checkout = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);

        using var response = await ActAsync(checkout, "pay");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task FakeAction_PayOnSupersededAttempt_IsRejected()
    {
        var stale = await OpenAsync();
        Clock.Advance(DomainCheckout.Window);
        await OpenAsync();

        using var response = await ActAsync(stale, "pay");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task FakeAction_PayAfterCompletion_IsRejected()
    {
        var checkout = await OpenAsync();
        using var paid = await ActAsync(checkout, "pay");

        using var response = await ActAsync(checkout, "pay");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(await EventsAsync());
    }

    [Fact]
    public async Task FakeAction_WithoutAntiforgeryToken_IsRejected()
    {
        var checkout = await OpenAsync();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/fake-checkout/{checkout}/pay");

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await EventsAsync());
    }

    [Fact]
    public async Task Render_FakeCheckoutPage_AllowsTheFormToRedirectToTheReturnOrigin()
    {
        var checkout = await OpenAsync();

        using var response = await Host.GetPublicAsync($"/fake-checkout/{checkout}");

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains($"form-action 'self' {TestProducts.FolioOrigin};", policy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Render_PaidCheckout_ShowsThePaymentState()
    {
        var checkout = await OpenAsync();
        using var paid = await ActAsync(checkout, "pay");

        using var response = await Host.GetPublicAsync($"/fake-checkout/{checkout}");

        var html = WebUtility.HtmlDecode(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
        );
        Assert.Contains("Оплата получена.", html, StringComparison.Ordinal);
    }

    private async Task<WireStatus> StatusAsync(DomainCheckoutId checkout)
    {
        var response = await ReadAsync(Elwark.Contracts.Billing.V1.CheckoutId.From(checkout));

        return response.Status;
    }
}
