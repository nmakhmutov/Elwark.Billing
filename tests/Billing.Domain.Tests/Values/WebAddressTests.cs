using Billing.Domain.Checkouts;

namespace Billing.Domain.Tests.Values;

public sealed class WebAddressTests
{
    private const string Prefix = "https://pay.example.test/";

    [Theory]
    [InlineData("https://pay.example.test/session?id=1#top")]
    [InlineData("HTTPS://PAY.example.test/")]
    [InlineData("https://xn--e1afmkfd.example.test/")]
    [InlineData("https://pay.example.test./")]
    [InlineData("https://pay.example.test/%D0%BF")]
    [InlineData("http://localhost:3000/")]
    [InlineData("http://127.0.0.1:3000/")]
    [InlineData("http://[::1]:3000/")]
    public void TryParse_AllowedAddress_ReturnsTrue(string value)
    {
        var parsed = WebAddress.TryParse(value, out _);

        Assert.True(parsed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" https://pay.example.test/")]
    [InlineData("https://pay.example.test/a b")]
    [InlineData("https://pay.example.test/\0")]
    [InlineData("https://pay.example.test/\n")]
    [InlineData("https://pay.example.test\\@attacker.test/")]
    [InlineData("https://user@pay.example.test/")]
    [InlineData("https:///path")]
    [InlineData("https:pay.example.test")]
    [InlineData("/relative")]
    [InlineData("ftp://pay.example.test/")]
    [InlineData("javascript:alert(1)")]
    [InlineData("http://pay.example.test/")]
    [InlineData("http://localhost./")]
    [InlineData("http://localhost.attacker.test/")]
    [InlineData("https://pay%2Eexample.test/")]
    [InlineData("https://%D0%BF.example.test/")]
    [InlineData("https://пример.test/")]
    [InlineData("https://ｐay.example.test/")]
    [InlineData("https://pay。example。test/")]
    public void TryParse_UnsafeAddress_ReturnsFalse(string? value)
    {
        var parsed = WebAddress.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Fact]
    public void TryParse_MaximumLength_ReturnsTrue()
    {
        var value = Prefix + new string('a', WebAddress.MaximumLength - Prefix.Length);

        var parsed = WebAddress.TryParse(value, out _);

        Assert.True(parsed);
    }

    [Fact]
    public void TryParse_OverTheMaximumLength_ReturnsFalse()
    {
        var value = Prefix + new string('a', WebAddress.MaximumLength - Prefix.Length + 1);

        var parsed = WebAddress.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Fact]
    public void TryParse_OverTheMaximumLengthOnceEncoded_ReturnsFalse()
    {
        var value = Prefix + new string('п', WebAddress.MaximumLength - Prefix.Length);

        var parsed = WebAddress.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Theory]
    [InlineData("https://пример.test/", true)]
    [InlineData("https://xn--e1afmkfd.test/", false)]
    [InlineData("https://pay.example.test/пример", false)]
    [InlineData("not an address", false)]
    public void NeedsPunycode_Address_TellsAboutTheHost(string value, bool expected)
    {
        var needs = WebAddress.NeedsPunycode(value);

        Assert.Equal(expected, needs);
    }

    [Fact]
    public void Constructor_HostedUrlWithNonAsciiHost_Throws()
    {
        Func<object> create = () => new HostedUrl("https://пример.test/");

        Assert.Throws<ArgumentException>(create);
    }

    [Fact]
    public void Constructor_HostedUrlWithNonAsciiPath_StoresTheEncodedForm()
    {
        var url = new HostedUrl("https://pay.example.test/п");

        Assert.Equal("https://pay.example.test/%D0%BF", url.Value);
    }

    [Fact]
    public void Constructor_ReturnUrlWithControlCharacter_Throws()
    {
        Func<object> create = () => new ReturnUrl("https://pay.example.test/\0");

        Assert.Throws<ArgumentException>(create);
    }

    [Theory]
    [InlineData("https://pay.example.test./done")]
    [InlineData("https://pay.example.test:8443/done")]
    [InlineData("https://xn--e1afmkfd.example.test/done")]
    public void Contains_LookAlikeOrigin_ReturnsFalse(string url)
    {
        WebOrigin.TryParse("https://pay.example.test", out var origin);

        var contains = origin!.Contains(new ReturnUrl(url));

        Assert.False(contains);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://пример.test")]
    [InlineData("https://pay%2Eexample.test")]
    [InlineData("https://pay.example.test/#top")]
    [InlineData("https://user@pay.example.test")]
    [InlineData("https://pay.example.test ")]
    [InlineData("http://pay.example.test")]
    public void TryParse_UnsafeOrigin_ReturnsFalse(string? value)
    {
        var parsed = WebOrigin.TryParse(value, out _);

        Assert.False(parsed);
    }

    [Theory]
    [InlineData("https://pay.example.test", true)]
    [InlineData("https://pay.example.test/", true)]
    [InlineData("https://xn--e1afmkfd.test", true)]
    [InlineData("http://localhost:3000", false)]
    public void TryParse_AllowedOrigin_ReportsItsSecurity(string value, bool secure)
    {
        WebOrigin.TryParse(value, out var origin);

        Assert.Equal(secure, origin?.IsSecure);
    }
}
