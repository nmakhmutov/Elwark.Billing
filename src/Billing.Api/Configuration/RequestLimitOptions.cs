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

    [Range(1, int.MaxValue)]
    public int WebhookBodyBytes { get; init; } = 131_072;

    [Range(1, 1_024)]
    public int WebhookUploads { get; init; } = 8;

    [Range(1, 1_024)]
    public int WebhookUploadsPerNetwork { get; init; } = 2;

    [Range(1, 1_024)]
    public int WebhookEvents { get; init; } = 4;

    [OptionsValidator]
    internal sealed partial class Validator : IValidateOptions<RequestLimitOptions>;
}
