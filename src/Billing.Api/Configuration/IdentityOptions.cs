using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

public sealed class IdentityOptions
{
    public const string SectionPath = "Billing:Identity";
    public const string AuthorityKey = SectionPath + ":" + nameof(Authority);

    public string Authority { get; set => field = value ?? ""; } = "";

    internal string Issuer => new Uri(Authority).AbsoluteUri;

    internal string Page(string path) =>
        new Uri(new Uri(Issuer.TrimEnd('/') + "/"), path).AbsoluteUri;

    internal sealed class Validator : IValidateOptions<IdentityOptions>
    {
        public ValidateOptionsResult Validate(string? name, IdentityOptions options) =>
            Uri.TryCreate(options.Authority, UriKind.Absolute, out var issuer)
            && issuer.Scheme == Uri.UriSchemeHttps
            && issuer.UserInfo.Length == 0
            && issuer.Query.Length == 0
            && issuer.Fragment.Length == 0
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail($"`{AuthorityKey}` must be an HTTPS issuer.");
    }
}
