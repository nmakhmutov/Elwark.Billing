using Billing.Domain;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeProviderOptions
{
    public const string SectionPath = "Billing";
    public const string PublicOriginKey = SectionPath + ":" + nameof(PublicOrigin);

    public string PublicOrigin { get; set => field = value ?? ""; } = "";

    internal sealed class Validator(IHostEnvironment environment) : IValidateOptions<FakeProviderOptions>
    {
        public ValidateOptionsResult Validate(string? name, FakeProviderOptions options) =>
            WebOrigin.TryParse(options.PublicOrigin, out var origin)
            && (origin.IsSecure || environment.IsDevelopment())
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(
                    $"`{PublicOriginKey}` must be the HTTPS origin of this service with an ASCII (punycode) host."
                );
    }
}
