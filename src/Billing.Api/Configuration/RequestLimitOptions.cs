using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

internal sealed partial class RequestLimitOptions
{
    public const string SectionPath = "RequestLimit";

    [Range(1, int.MaxValue)]
    public int HttpBodyBytes { get; init; } = 1_048_576;

    [Range(1, int.MaxValue)]
    public int GrpcReceiveBytes { get; init; } = 4_194_304;

    [OptionsValidator]
    internal sealed partial class Validator : IValidateOptions<RequestLimitOptions>;
}
