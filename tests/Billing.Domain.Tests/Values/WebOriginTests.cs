using Billing.Domain.Checkouts;

namespace Billing.Domain.Tests.Values;

public sealed class WebOriginTests
{
    private const string Origin = "https://folio.example.test";

    [Theory]
    [InlineData("https://folio.example.test/done?state=1")]
    [InlineData("https://FOLIO.example.test:443/done")]
    public void Contains_SameOrigin_ReturnsTrue(string url)
    {
        WebOrigin.TryParse(Origin, out var origin);

        var contains = origin!.Contains(new ReturnUrl(url));

        Assert.True(contains);
    }

    [Theory]
    [InlineData("https://folio.example.test.attacker.test/")]
    [InlineData("https://xfolio.example.test/")]
    [InlineData("https://folio.example.test:444/")]
    public void Contains_OtherOrigin_ReturnsFalse(string url)
    {
        WebOrigin.TryParse(Origin, out var origin);

        var contains = origin!.Contains(new ReturnUrl(url));

        Assert.False(contains);
    }

    [Theory]
    [InlineData("https://user@folio.example.test/")]
    [InlineData("http://folio.example.test/")]
    [InlineData("https://folio.example.test\\@attacker.test/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/relative")]
    public void TryParse_UnsafeReturnUrl_ReturnsFalse(string value)
    {
        var parsed = ReturnUrl.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Theory]
    [InlineData("https://folio.example.test/path")]
    [InlineData("https://folio.example.test/?query=1")]
    public void TryParse_OriginWithPath_ReturnsFalse(string value)
    {
        var parsed = WebOrigin.TryParse(value, out _);

        Assert.False(parsed);
    }
}
