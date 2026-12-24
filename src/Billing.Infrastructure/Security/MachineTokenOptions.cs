using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Security;

public sealed class MachineTokenOptions
{
    public const string SectionPath = "MachineTokens";
    public const string ApiClientId = "elwark.billing.api";

    public Uri? Endpoint { get; init; }

    public string ClientId { get; init; } = ApiClientId;

    public string ClientSecret { get; init; } = string.Empty;

    internal sealed class Validator(bool required) : IValidateOptions<MachineTokenOptions>
    {
        public ValidateOptionsResult Validate(string? name, MachineTokenOptions options)
        {
            if (!required)
                return ValidateOptionsResult.Success;

            var failures = new List<string>();
            if (options.ClientId != ApiClientId)
                failures.Add($"{SectionPath}:{nameof(ClientId)} must be {ApiClientId}.");

            if (options.ClientSecret.IsEmpty)
                failures.Add($"{SectionPath}:{nameof(ClientSecret)} is required.");

            if (options.Endpoint is not { IsAbsoluteUri: true, Scheme: "https", UserInfo: "" })
                failures.Add($"{SectionPath}:{nameof(Endpoint)} must be an HTTPS URI.");

            return failures.IsEmpty
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(failures);
        }
    }
}
