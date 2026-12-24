using System.ComponentModel.DataAnnotations;
using Billing.Worker.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Worker.Security;

internal sealed class MachineTokenOptions
{
    public const string SectionPath = "MachineTokens";
    public const string WorkerClientId = "elwark.billing.worker";

    public Uri? Endpoint { get; init; }

    [Required]
    public string ClientId { get; init; } = WorkerClientId;

    [Required]
    public string ClientSecret { get; init; } = string.Empty;

    internal sealed class Validator : IValidateOptions<MachineTokenOptions>
    {
        public ValidateOptionsResult Validate(string? name, MachineTokenOptions options)
        {
            var failures = new List<string>();
            if (options.ClientId != WorkerClientId)
                failures.Add($"{SectionPath}:{nameof(ClientId)} must be {WorkerClientId}.");

            if (options.Endpoint is not { IsAbsoluteUri: true, Scheme: "https", UserInfo: "" })
                failures.Add($"{SectionPath}:{nameof(Endpoint)} must be an HTTPS URI.");

            return failures.IsEmpty
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(failures);
        }
    }
}
