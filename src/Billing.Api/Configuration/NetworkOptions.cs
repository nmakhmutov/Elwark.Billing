using System.Net;
using System.Security.Authentication;
using Billing.Domain.Extensions;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

public sealed class NetworkOptions
{
    public const string SectionPath = "Network";
    public const string PublicPortKey = SectionPath + ":" + nameof(PublicPort);
    public const string GrpcPortKey = SectionPath + ":" + nameof(GrpcPort);
    public const string PublicHostKey = SectionPath + ":" + nameof(PublicHost);
    public const string GrpcAllowedHostsKey = SectionPath + ":" + nameof(GrpcAllowedHosts);
    public const string KestrelEndpointsKey = "Kestrel:Endpoints";
    public const int DefaultPublicPort = 8080;
    public const int DefaultGrpcPort = 8081;
    public const char HostSeparator = ',';

    public int PublicPort { get; set; } = DefaultPublicPort;

    public int GrpcPort { get; set; } = DefaultGrpcPort;

    public string PublicHost { get; set => field = value ?? ""; } = "";

    public string GrpcAllowedHosts { get; set => field = value ?? ""; } = "";

    public string[] GetGrpcAllowedHosts() =>
        GrpcAllowedHosts.Split(HostSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    internal sealed class Validator(IConfiguration configuration, IHostEnvironment environment)
        : IValidateOptions<NetworkOptions>
    {
        private const int MinimumPort = 1;
        private const int MaximumPort = 65535;

        public ValidateOptionsResult Validate(string? name, NetworkOptions options)
        {
            var failures = new List<string>();
            if (options.PublicPort is < MinimumPort or > MaximumPort)
                failures.Add($"`{PublicPortKey}` must be a TCP port.");

            if (options.GrpcPort is < MinimumPort or > MaximumPort)
                failures.Add($"`{GrpcPortKey}` must be a TCP port.");

            if (options.GrpcPort == options.PublicPort)
                failures.Add($"`{GrpcPortKey}` must differ from `{PublicPortKey}`.");

            ValidateHosts(options, failures);
            ValidateEndpoints(options, failures);

            return failures.IsEmpty ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }

        private void ValidateHosts(NetworkOptions options, List<string> failures)
        {
            if (options.PublicHost.IsEmpty)
            {
                if (!environment.IsDevelopment())
                    failures.Add($"`{PublicHostKey}` is required outside Development.");
            }
            else if (!IsAllowedHost(options.PublicHost) || !options.PublicHost.All(char.IsAscii))
            {
                failures.Add($"`{PublicHostKey}` must be an ASCII host name without scheme, port or wildcard.");
            }

            var grpcHosts = options.GetGrpcAllowedHosts();
            if (grpcHosts.IsEmpty)
            {
                if (!environment.IsDevelopment())
                    failures.Add($"`{GrpcAllowedHostsKey}` is required outside Development.");
            }
            else if (!grpcHosts.All(IsAllowedHost))
            {
                failures.Add($"`{GrpcAllowedHostsKey}` must list host names separated by `{HostSeparator}`.");
            }
        }

        private void ValidateEndpoints(NetworkOptions options, List<string> failures)
        {
            var endpoints = configuration.GetSection(KestrelEndpointsKey)
                .GetChildren()
                .ToArray();
            if (endpoints.IsEmpty)
            {
                if (!environment.IsDevelopment())
                    failures.Add($"`{KestrelEndpointsKey}` must configure both ports outside Development.");

                return;
            }

            var ports = new HashSet<int>();
            foreach (var endpoint in endpoints)
            {
                var address = ReadAddress(endpoint["Url"]);
                if (address is null
                    || (address.Port != options.PublicPort && address.Port != options.GrpcPort))
                {
                    failures.Add($"`{endpoint.Path}:Url` must use `{PublicPortKey}` or `{GrpcPortKey}`.");

                    continue;
                }

                ports.Add(address.Port);
                if (address.Port == options.GrpcPort)
                    ValidateGrpcEndpoint(endpoint, address, failures);
            }

            if (!ports.Contains(options.PublicPort))
                failures.Add($"`{KestrelEndpointsKey}` has no endpoint on `{PublicPortKey}`.");

            if (!ports.Contains(options.GrpcPort))
                failures.Add($"`{KestrelEndpointsKey}` has no endpoint on `{GrpcPortKey}`.");
        }

        private void ValidateGrpcEndpoint(
            IConfigurationSection endpoint,
            BindingAddress address,
            List<string> failures
        )
        {
            if (!string.Equals(endpoint["Protocols"], nameof(HttpProtocols.Http2), StringComparison.OrdinalIgnoreCase))
                failures.Add($"`{endpoint.Path}:Protocols` must be {nameof(HttpProtocols.Http2)}.");

            if (environment.IsDevelopment())
                return;

            if (!string.Equals(address.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
                failures.Add($"`{endpoint.Path}:Url` must use HTTPS outside Development.");

            var protocols = endpoint.GetSection("SslProtocols")
                .GetChildren()
                .Select(protocol => protocol.Value)
                .ToArray();
            if (protocols is not [{ } single]
                || !string.Equals(single, nameof(SslProtocols.Tls13), StringComparison.OrdinalIgnoreCase))
                failures.Add($"`{endpoint.Path}:SslProtocols` must allow only {nameof(SslProtocols.Tls13)}.");
        }

        private static BindingAddress? ReadAddress(string? url)
        {
            if (url.IsEmpty)
                return null;

            try
            {
                return BindingAddress.Parse(url);
            }
            catch (FormatException)
            {
                return null;
            }
        }

        private static bool IsAllowedHost(string value)
        {
            var result = Uri.CheckHostName(value);

            return result switch
            {
                UriHostNameType.Dns => true,
                UriHostNameType.IPv4 => !IPAddress.Any.Equals(IPAddress.Parse(value)),
                UriHostNameType.IPv6 => value.Length > 2
                    && value[0] == '['
                    && value[^1] == ']'
                    && !IPAddress.IPv6Any.Equals(IPAddress.Parse(value[1..^1])),
                _ => false
            };
        }
    }
}
