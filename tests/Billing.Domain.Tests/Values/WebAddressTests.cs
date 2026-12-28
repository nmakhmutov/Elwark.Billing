using Billing.Domain.Checkouts;

namespace Billing.Domain.Tests.Values;

public sealed class WebAddressTests
{
    private const string Prefix = "https://pay.example.test/";

    [Fact]
    public void TryParse_AllowedAddress_ReturnsTrue()
    {
        string[] cases =
        [
            "https://pay.example.test/session?id=1#top",
            "HTTPS://PAY.example.test/",
            "https://xn--e1afmkfd.example.test/",
            "https://pay.example.test./",
            "https://pay.example.test/%D0%BF",
            "http://localhost:3000/",
            "http://127.0.0.1:3000/",
            "http://[::1]:3000/"
        ];

        Assert.All(cases, value => Assert.True(WebAddress.TryParse(value, out _)));
    }

    [Fact]
    public void TryParse_UnsafeAddress_ReturnsFalse()
    {
        string?[] cases =
        [
            null,
            "",
            " ",
            " https://pay.example.test/",
            "https://pay.example.test/a b",
            "https://pay.example.test/\0",
            "https://pay.example.test/\n",
            "https://pay.example.test\\@attacker.test/",
            "https://user@pay.example.test/",
            "https:///path",
            "https:pay.example.test",
            "/relative",
            "ftp://pay.example.test/",
            "javascript:alert(1)",
            "http://pay.example.test/",
            "http://localhost./",
            "http://localhost.attacker.test/",
            "https://pay%2Eexample.test/",
            "https://%D0%BF.example.test/",
            "https://пример.test/",
            "https://ｐay.example.test/",
            "https://pay。example。test/"
        ];

        Assert.All(cases, value => Assert.False(WebAddress.TryParse(value, out _)));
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

    [Fact]
    public void NeedsPunycode_Address_TellsAboutTheHost()
    {
        (string value, bool expected)[] cases =
        [
            ("https://пример.test/", true),
            ("https://xn--e1afmkfd.test/", false),
            ("https://pay.example.test/пример", false),
            ("not an address", false)
        ];

        Assert.All(cases, item => Assert.Equal(item.expected, WebAddress.NeedsPunycode(item.value)));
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

    [Fact]
    public void Contains_LookAlikeOrigin_ReturnsFalse()
    {
        string[] cases =
        [
            "https://pay.example.test./done",
            "https://pay.example.test:8443/done",
            "https://xn--e1afmkfd.example.test/done"
        ];

        Assert.All(cases, url =>
        {
            WebOrigin.TryParse("https://pay.example.test", out var origin);

            var contains = origin!.Contains(new ReturnUrl(url));

            Assert.False(contains);
        });
    }

    [Fact]
    public void TryParse_UnsafeOrigin_ReturnsFalse()
    {
        string?[] cases =
        [
            null,
            "",
            "https://пример.test",
            "https://pay%2Eexample.test",
            "https://pay.example.test/#top",
            "https://user@pay.example.test",
            "https://pay.example.test ",
            "http://pay.example.test"
        ];

        Assert.All(cases, value => Assert.False(WebOrigin.TryParse(value, out _)));
    }

    [Fact]
    public void TryParse_AllowedOrigin_ReportsItsSecurity()
    {
        (string value, bool secure)[] cases =
        [
            ("https://pay.example.test", true),
            ("https://pay.example.test/", true),
            ("https://xn--e1afmkfd.test", true),
            ("http://localhost:3000", false)
        ];

        Assert.All(cases, item =>
        {
            WebOrigin.TryParse(item.value, out var origin);

            Assert.Equal(item.secure, origin?.IsSecure);
        });
    }
}
