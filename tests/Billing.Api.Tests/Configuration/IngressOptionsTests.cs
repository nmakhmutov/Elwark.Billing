using Billing.Api.Configuration;
using Billing.Api.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Billing.Api.Tests.Configuration;

public sealed class IngressOptionsTests
{
    private static readonly IConfiguration Configuration = new ConfigurationBuilder().Build();

    [Fact]
    public void ApplyTrustedIngress_DefaultMode_ForwardsNothing()
    {
        var options = new ForwardedHeadersOptions();

        options.ApplyTrustedIngress(Configuration, new IngressOptions());

        Assert.Equal(ForwardedHeaders.None, options.ForwardedHeaders);
    }

    [Fact]
    public void ApplyTrustedIngress_TrustedProxy_TrustsOnlyListedSources()
    {
        var options = new ForwardedHeadersOptions();
        var ingress = new IngressOptions
        {
            Mode = TrustedIngress.TrustedProxyMode,
            KnownProxies = "10.0.0.1",
            KnownNetworks = "10.1.0.0/16"
        };

        options.ApplyTrustedIngress(Configuration, ingress);

        Assert.Equal("10.0.0.1", Assert.Single(options.KnownProxies).ToString());
        Assert.Equal("10.1.0.0/16", Assert.Single(options.KnownIPNetworks).ToString());
    }

    [Theory]
    [InlineData("Unknown", "", "")]
    [InlineData(TrustedIngress.DirectMode, "10.0.0.1", "")]
    [InlineData(TrustedIngress.TrustedProxyMode, "0.0.0.0", "")]
    [InlineData(TrustedIngress.TrustedProxyMode, "", "0.0.0.0/0")]
    public void ApplyTrustedIngress_UnsafeSettings_Throws(string mode, string proxies, string networks)
    {
        var ingress = new IngressOptions { Mode = mode, KnownProxies = proxies, KnownNetworks = networks };

        Assert.Throws<OptionsValidationException>(
            () => new ForwardedHeadersOptions().ApplyTrustedIngress(Configuration, ingress)
        );
    }
}
