using Billing.Domain.Extensions;
using Microsoft.Extensions.Options;

namespace Billing.Infrastructure.Providers;

internal sealed class FakeWebhookOptions
{
    public const string SectionPath = "Billing:Providers:Fake";
    public const string WebhookSecretKey = SectionPath + ":" + nameof(WebhookSecret);
    public const int ShortestSecret = 32;

    public string WebhookSecret { get; set => field = value ?? ""; } = "";

    internal sealed class Validator : IValidateOptions<FakeWebhookOptions>
    {
        public ValidateOptionsResult Validate(string? name, FakeWebhookOptions options) =>
            options.WebhookSecret.IsEmpty || options.WebhookSecret.Length >= ShortestSecret
                ? ValidateOptionsResult.Success
                : ValidateOptionsResult.Fail(
                    $"`{WebhookSecretKey}` must be empty or at least {ShortestSecret} characters long."
                );
    }
}
