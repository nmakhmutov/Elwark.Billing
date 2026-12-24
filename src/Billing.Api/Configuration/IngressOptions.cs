using System.Globalization;
using Billing.Api.Hosting;
using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

public sealed class IngressOptions
{
    public const string SectionPath = "Ingress";
    public const string ModeKey = SectionPath + ":" + nameof(Mode);
    public const string KnownNetworksKey = SectionPath + ":" + nameof(KnownNetworks);
    public const string KnownProxiesKey = SectionPath + ":" + nameof(KnownProxies);
    public const string ClientIpHeaderKey = SectionPath + ":" + nameof(ClientIpHeader);
    public const string ForwardLimitKey = SectionPath + ":" + nameof(ForwardLimit);

    public string Mode { get; set => field = value ?? ""; } = "";

    public string KnownNetworks { get; set => field = value ?? ""; } = "";

    public string KnownProxies { get; set => field = value ?? ""; } = "";

    public string ClientIpHeader { get; set => field = value ?? ""; } = "";

    public string ForwardLimit { get; set => field = value ?? ""; } = "";

    internal OptionsValidationException Invalid(string key, string reason) =>
        new(Options.DefaultName, typeof(IngressOptions), [$"`{key}` {reason}."]);

    internal void RejectProxySettings()
    {
        (string Key, string Value)[] proxySettings =
        [
            (KnownNetworksKey, KnownNetworks),
            (KnownProxiesKey, KnownProxies),
            (ClientIpHeaderKey, ClientIpHeader),
            (ForwardLimitKey, ForwardLimit)
        ];
        foreach (var (key, value) in proxySettings)
        {
            if (value.Length > 0)
                throw Invalid(
                    key,
                    $"cannot be set with {TrustedIngress.DirectMode} mode; use {TrustedIngress.TrustedProxyMode}"
                );
        }
    }

    internal int ReadForwardLimit()
    {
        if (ForwardLimit.Length == 0) return TrustedIngress.DefaultForwardLimit;

        if (!int.TryParse(ForwardLimit, NumberStyles.None, CultureInfo.InvariantCulture, out var limit)
            || limit is < 1 or > TrustedIngress.MaxForwardLimit)
            throw Invalid(ForwardLimitKey, $"must be between 1 and {TrustedIngress.MaxForwardLimit}");

        return limit;
    }

    internal sealed class Validator(IConfiguration configuration) : IValidateOptions<IngressOptions>
    {
        public ValidateOptionsResult Validate(string? name, IngressOptions options)
        {
            var supported = typeof(IngressOptions)
                .GetProperties()
                .Select(property => property.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var failures = configuration
                .GetSection(SectionPath)
                .GetChildren()
                .Where(child => !supported.Contains(child.Key) || child.GetChildren().IsNotEmpty)
                .Select(child => $"`{child.Path}` is an unsupported configuration key.")
                .ToArray();

            return failures.IsEmpty ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
