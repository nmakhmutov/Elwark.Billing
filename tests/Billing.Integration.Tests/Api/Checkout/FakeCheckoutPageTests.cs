using System.Net;
using System.Text.RegularExpressions;
using Billing.Domain.PaymentProviders;
using Billing.Integration.Tests.Support;

namespace Billing.Integration.Tests.Api.Checkout;

public sealed class FakeCheckoutPageTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    private const string Buttons = "<button type=\"submit\"[^>]*>([^<]+)</button>";
    private const string DisabledButtons = "<button type=\"submit\" disabled=\"disabled\">([^<]+)</button>";
    private const string AntiforgeryField = "name=\"__RequestVerificationToken\"";

    [Fact]
    public async Task Render_FakeCheckoutPage_ContainsPayDeclineRefundButtonsAndLegalLinks()
    {
        var session = await CreateAsync();

        using var response = await Host.GetPublicAsync(new Uri(session.Url).PathAndQuery);

        var html = WebUtility.HtmlDecode(
            await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)
        );
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Оплатить", "Отклонить", "Вернуть деньги"], Captions(html, Buttons));
        Assert.Equal(["Вернуть деньги"], Captions(html, DisabledButtons));
        Assert.Contains($"{BillingFactory.Issuer}legal/terms", html, StringComparison.Ordinal);
        Assert.Contains($"{BillingFactory.Issuer}legal/privacy", html, StringComparison.Ordinal);
        Assert.Contains(AntiforgeryField, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Render_FakeCheckoutPage_ForbidsCachingFramingAndScripts()
    {
        var session = await CreateAsync();

        using var response = await Host.GetPublicAsync(new Uri(session.Url).PathAndQuery);

        var policy = Assert.Single(response.Headers.GetValues("Content-Security-Policy"));
        Assert.True(response.Headers.CacheControl!.NoStore);
        Assert.Equal("DENY", Assert.Single(response.Headers.GetValues("X-Frame-Options")));
        Assert.StartsWith("default-src 'none';", policy, StringComparison.Ordinal);
        Assert.Contains("frame-ancestors 'none'", policy, StringComparison.Ordinal);
        Assert.DoesNotContain("script-src", policy, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Render_ExpiredSession_ShowsNoButtons()
    {
        var session = await CreateAsync();
        Clock.Advance(Domain.Checkouts.Checkout.Window);

        using var response = await Host.GetPublicAsync(new Uri(session.Url).PathAndQuery);

        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Empty(Captions(html, Buttons));
    }

    [Fact]
    public async Task Render_FakeCheckoutPage_ShowsThePriceInMajorUnits()
    {
        var session = await CreateAsync();

        using var response = await Host.GetPublicAsync(new Uri(session.Url).PathAndQuery);

        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("49.00 EUR", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Render_HostileSku_IsEncoded()
    {
        const string hostile = "<script>alert(1)</script>";
        await Postgres.SeedOfferAsync(hostile, TestProducts.Folio, PaymentProvider.Fake);
        var session = await CreateAsync(CheckoutRequest(sku: hostile));

        using var response = await Host.GetPublicAsync(new Uri(session.Url).PathAndQuery);

        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Render_FakeCheckoutPageOnTheGrpcPort_ReturnsNotFound()
    {
        var session = await CreateAsync();

        using var response = await Host.GetInternalAsync(new Uri(session.Url).PathAndQuery);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Render_UnknownCheckout_ReturnsNotFound()
    {
        var path = $"/fake-checkout/{Guid.CreateVersion7()}";

        using var response = await Host.GetPublicAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static string[] Captions(string html, string pattern) =>
        Regex.Matches(html, pattern)
            .Select(match => match.Groups[1].Value)
            .ToArray();
}
