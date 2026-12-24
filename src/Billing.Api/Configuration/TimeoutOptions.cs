using System.ComponentModel.DataAnnotations;
using Microsoft.Extensions.Options;

namespace Billing.Api.Configuration;

internal sealed partial class TimeoutOptions
{
    public const string SectionPath = "Timeout";

    [Range(1, 3_600)]
    public int HttpSeconds { get; init; } = 30;

    [Range(1, 3_600)]
    public int GrpcMaintenanceSeconds { get; init; } = 120;

    [Range(1, 3_600)]
    public int GrpcCheckoutSeconds { get; init; } = 20;

    [Range(1, 3_600)]
    public int WebhookSeconds { get; init; } = 10;

    [Range(1, 3_600)]
    public int WebhookBodySeconds { get; init; } = 3;

    [OptionsValidator]
    internal sealed partial class Validator : IValidateOptions<TimeoutOptions>;
}
