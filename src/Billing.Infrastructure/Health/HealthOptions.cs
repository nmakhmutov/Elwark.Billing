using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Health;

public sealed class HealthOptions
{
    public const string SectionPath = "Health";

    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan CacheDuration { get; set; } = TimeSpan.FromSeconds(2);

    internal sealed class Validator : IValidateOptions<HealthOptions>
    {
        public ValidateOptionsResult Validate(string? name, HealthOptions options)
        {
            var failures = new List<string>();
            if (options.Timeout <= TimeSpan.Zero || options.Timeout.TotalMilliseconds > uint.MaxValue - 1)
                failures.Add($"`{SectionPath}:{nameof(Timeout)}` must be a positive timer duration.");

            if (options.CacheDuration <= TimeSpan.Zero)
                failures.Add($"`{SectionPath}:{nameof(CacheDuration)}` must be positive.");

            return failures.IsEmpty ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
        }
    }
}
