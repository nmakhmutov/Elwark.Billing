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
        typeof(Checkout)
            .GetProperty(nameof(Checkout.Status))!
            .SetValue(_checkout, CheckoutStatus.Completed);

        var supersede = () => _checkout.Supersede(Now + Checkout.Window);

        Assert.Throws<CheckoutException>(supersede);
        Assert.Null(_checkout.SupersededAt);
    }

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
