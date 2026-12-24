using System.Net;
using Billing.Api.Configuration;
using Billing.Domain.Extensions;
using Microsoft.AspNetCore.HttpOverrides;
using IPNetwork = System.Net.IPNetwork;

namespace Billing.Api.Hosting;

internal static class TrustedIngress
{
    public const string DirectMode = "Direct";
    public const string TrustedProxyMode = "TrustedProxy";
    public const string DefaultClientIpHeader = "X-Forwarded-For";
    public const int DefaultForwardLimit = 1;
    public const int MaxForwardLimit = 3;
    public const string AutomaticForwardingKey = "ForwardedHeaders_Enabled";

    extension(ForwardedHeadersOptions options)
    {
        public void ApplyTrustedIngress(IConfiguration configuration, IngressOptions ingress)
        {
            if (configuration.GetValue<bool>(AutomaticForwardingKey))
                throw ingress.Invalid(
                    AutomaticForwardingKey,
                    $"must be disabled; configure {IngressOptions.ModeKey} instead"
                );

            var mode = ingress.Mode.Length > 0 ? ingress.Mode : DirectMode;
            if (string.Equals(mode, DirectMode, StringComparison.OrdinalIgnoreCase))
            {
                ingress.RejectProxySettings();
                options.ForwardedHeaders = ForwardedHeaders.None;

                return;
            }

            if (!string.Equals(mode, TrustedProxyMode, StringComparison.OrdinalIgnoreCase))
                throw ingress.Invalid(IngressOptions.ModeKey, $"must be {DirectMode} or {TrustedProxyMode}");

            options.ApplyTrustedProxy(ingress);
        }

        private void ApplyTrustedProxy(IngressOptions ingress)
        {
            var header = ingress.ClientIpHeader.Length > 0 ? ingress.ClientIpHeader : DefaultClientIpHeader;
            if (!header.All(static character => char.IsAsciiLetterOrDigit(character) || character == '-'))
                throw ingress.Invalid(IngressOptions.ClientIpHeaderKey, "must be an HTTP header name");

            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardedForHeaderName = header;
            options.ForwardLimit = ingress.ReadForwardLimit();
            options.RequireHeaderSymmetry = false;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            foreach (var entry in ingress.KnownProxies.SplitList())
            {
                if (!IPAddress.TryParse(entry, out var address)
                    || address.Equals(IPAddress.Any)
                    || address.Equals(IPAddress.IPv6Any))
                    throw ingress.Invalid(IngressOptions.KnownProxiesKey, "must contain explicit IP addresses");

                options.KnownProxies.Add(address);
            }

            foreach (var entry in ingress.KnownNetworks.SplitList())
            {
                if (!IPNetwork.TryParse(entry, out var network) || network.PrefixLength == 0)
                    throw ingress.Invalid(
                        IngressOptions.KnownNetworksKey,
                        "must contain CIDR networks with a nonzero prefix length"
                    );

                options.KnownIPNetworks.Add(network);
            }
        }

        public bool TrustsAnySource() =>
            options.ForwardedHeaders != ForwardedHeaders.None
            && options.KnownProxies.IsEmpty
            && options.KnownIPNetworks.IsEmpty;
    }

    extension(string value)
    {
        private string[] SplitList() =>
            value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
