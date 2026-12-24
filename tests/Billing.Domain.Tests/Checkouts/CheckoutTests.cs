using Billing.Domain.Checkouts;

namespace Billing.Domain.Tests.Checkouts;

public sealed class CheckoutTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly HostedUrl Url = new("https://pay.example.test/session");

    private readonly Checkout _checkout = Checkout.Reserve(
        new CheckoutId(Guid.CreateVersion7()),
        Request(),
        new CheckoutQuote(
            new PriceId(Guid.CreateVersion7()),
            new Money(100, new Currency("EUR")),
            SkuAttributes.None,
            new ProviderId("fake"),
            new ProviderItem("item")
        ),
        Now + Checkout.Window,
        Now
    );

    [Fact]
    public void Matches_SameRequest_ReturnsTrue()
    {
        var matches = _checkout.Matches(Request());

        Assert.True(matches);
    }

    [Theory]
    [InlineData("other", null, "https://folio.example.test/done")]
    [InlineData("sku", "DE", "https://folio.example.test/done")]
    [InlineData("sku", null, "https://folio.example.test/other")]
    public void Matches_ChangedRequest_ReturnsFalse(string sku, string? country, string returnUrl)
    {
        var request = Request(sku, country, returnUrl);

        var matches = _checkout.Matches(request);

        Assert.False(matches);
    }

    [Fact]
    public void Reserve_DefaultCountry_Throws()
    {
        var request = Request() with { Country = default(Country) };
        var quote = new CheckoutQuote(
            new PriceId(Guid.CreateVersion7()),
            new Money(100, new Currency("EUR")),
            SkuAttributes.None,
            new ProviderId("fake"),
            new ProviderItem("item")
        );

        var reserve = () => Checkout.Reserve(
            new CheckoutId(Guid.CreateVersion7()),
            request,
            quote,
            Now + Checkout.Window,
            Now
        );

        Assert.Throws<CheckoutException>(reserve);
    }

    [Fact]
    public void StateAt_EndOfTheWindow_IsExpiredWithoutUrl()
    {
        _checkout.Host(Url, Now);

        var state = _checkout.StateAt(Now + Checkout.Window);

        Assert.Equal(CheckoutStatus.Expired, state.Status);
        Assert.Null(state.Url);
    }

    [Fact]
    public void Host_AfterExpiry_Throws()
    {
        var host = () => _checkout.Host(Url, Now + Checkout.Window);

        Assert.Throws<CheckoutException>(host);
    }

    [Fact]
    public void Fail_HostedCheckout_Throws()
    {
        _checkout.Host(Url, Now);

        var fail = () => _checkout.Fail(Now);

        Assert.Throws<CheckoutException>(fail);
    }

    [Fact]
    public void Supersede_CompletedCheckout_Throws()
    {
        _checkout.ConfirmPayment(Payment(), Now);

        var supersede = () => _checkout.Supersede(Now + Checkout.Window);

        Assert.Throws<CheckoutException>(supersede);
        Assert.Null(_checkout.SupersededAt);
    }

    [Fact]
    public void ConfirmPayment_MatchingPayment_CompletesTheCheckout()
    {
        var result = _checkout.ConfirmPayment(Payment(), Now);

        Assert.IsType<CheckoutPaymentResult.Completed>(result);
        Assert.Equal(CheckoutStatus.Completed, _checkout.Status);
        Assert.Equal(new ProviderOrderId("order-1"), _checkout.ProviderOrderId);
    }

    [Fact]
    public void ConfirmPayment_SameOrderAgain_ReturnsRepeated()
    {
        _checkout.ConfirmPayment(Payment(), Now);

        var result = _checkout.ConfirmPayment(Payment(), Now + Checkout.Window);

        Assert.IsType<CheckoutPaymentResult.Repeated>(result);
        Assert.Equal(Now, _checkout.UpdatedAt);
    }

    [Fact]
    public void ConfirmPayment_WithoutProviderOrder_Throws()
    {
        var payment = Payment() with { OrderId = default };

        var confirm = () => _checkout.ConfirmPayment(payment, Now);

        Assert.Throws<CheckoutException>(confirm);
    }

    [Fact]
    public void ConfirmPayment_ForeignProviderOnSupersededAttempt_ReturnsMismatch()
    {
        _checkout.Supersede(Now);

        var result = _checkout.ConfirmPayment(Payment(provider: "other"), Now);

        Assert.IsType<CheckoutPaymentResult.Mismatch>(result);
    }

    [Fact]
    public void ConfirmPayment_SupersededAttemptWithAnotherAmount_ReturnsSuperseded()
    {
        _checkout.Supersede(Now);

        var result = _checkout.ConfirmPayment(Payment(amount: 1), Now);

        Assert.IsType<CheckoutPaymentResult.Superseded>(result);
        Assert.Equal(CheckoutStatus.Pending, _checkout.Status);
        Assert.Null(_checkout.ProviderOrderId);
    }

    [Fact]
    public void ConfirmPayment_SecondOrderWithAnotherAmount_ReturnsAlreadyPaid()
    {
        _checkout.ConfirmPayment(Payment(), Now);

        var result = _checkout.ConfirmPayment(Payment(order: "order-2", amount: 1), Now);

        Assert.IsType<CheckoutPaymentResult.AlreadyPaid>(result);
        Assert.Equal(new ProviderOrderId("order-1"), _checkout.ProviderOrderId);
    }

    [Theory]
    [InlineData(101, "item")]
    [InlineData(100, "another")]
    [InlineData(100, null)]
    public void ConfirmPayment_OtherThanQuoted_ReturnsMismatch(long amount, string? item)
    {
        var result = _checkout.ConfirmPayment(Payment(amount: amount, item: item), Now);

        Assert.IsType<CheckoutPaymentResult.Mismatch>(result);
        Assert.Equal(CheckoutStatus.Pending, _checkout.Status);
    }

    [Theory]
    [InlineData("item")]
    [InlineData(null)]
    public void Decline_MatchingPayment_FailsTheCheckout(string? item)
    {
        var result = _checkout.Decline(Payment(item: item), Now);

        Assert.IsType<CheckoutDeclineResult.Declined>(result);
        Assert.Equal(CheckoutStatus.Failed, _checkout.Status);
        Assert.Equal(Now, _checkout.DeclinedAt);
    }

    [Fact]
    public void Decline_Again_KeepsTheFirstTime()
    {
        _checkout.Decline(Payment(), Now);

        var result = _checkout.Decline(Payment(), Now + Checkout.Window);

        Assert.IsType<CheckoutDeclineResult.Declined>(result);
        Assert.Equal(Now, _checkout.DeclinedAt);
    }

    [Fact]
    public void Decline_WithoutProviderOrder_Throws()
    {
        var payment = Payment() with { OrderId = default };

        var decline = () => _checkout.Decline(payment, Now);

        Assert.Throws<CheckoutException>(decline);
    }

    [Fact]
    public void Decline_ForeignProviderOnCompletedCheckout_ReturnsMismatch()
    {
        _checkout.ConfirmPayment(Payment(), Now);

        var result = _checkout.Decline(Payment(provider: "other"), Now);

        Assert.IsType<CheckoutDeclineResult.Mismatch>(result);
    }

    [Fact]
    public void Decline_CompletedCheckoutWithAnotherAmount_IsIgnored()
    {
        _checkout.ConfirmPayment(Payment(), Now);

        var result = _checkout.Decline(Payment(amount: 1), Now);

        Assert.IsType<CheckoutDeclineResult.Ignored>(result);
        Assert.Equal(CheckoutStatus.Completed, _checkout.Status);
        Assert.Null(_checkout.DeclinedAt);
    }

    [Fact]
    public void Decline_SupersededAttempt_IsIgnored()
    {
        _checkout.Supersede(Now);

        var result = _checkout.Decline(Payment(), Now);

        Assert.IsType<CheckoutDeclineResult.Ignored>(result);
        Assert.Equal(CheckoutStatus.Pending, _checkout.Status);
    }

    [Theory]
    [InlineData(101, "item")]
    [InlineData(100, "another")]
    public void Decline_OtherThanQuoted_ReturnsMismatch(long amount, string item)
    {
        var result = _checkout.Decline(Payment(amount: amount, item: item), Now);

        Assert.IsType<CheckoutDeclineResult.Mismatch>(result);
        Assert.Equal(CheckoutStatus.Pending, _checkout.Status);
    }

    private static PaymentConfirmation Payment(
        string provider = "fake",
        string order = "order-1",
        long amount = 100,
        string? item = "item"
    ) =>
        new(
            new ProviderId(provider),
            new ProviderOrderId(order),
            new Money(amount, new Currency("EUR")),
            ProviderItem.TryParse(item, out var parsed) ? parsed : null
        );

    private static CheckoutRequest Request(
        string sku = "sku",
        string? country = null,
        string returnUrl = "https://folio.example.test/done"
    ) =>
        new(
            new ProductId("folio"),
            new AccountId(42),
            new IdempotencyKey("key"),
            new SkuId(sku),
            Country.TryParse(country, out var parsed) ? parsed : null,
            new ReturnUrl(returnUrl)
        );
}
