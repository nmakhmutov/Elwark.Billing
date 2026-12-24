using System.Net;
using Billing.Integration.Tests.Support;
using Microsoft.Extensions.Options;

namespace Billing.Integration.Tests.Payments;

public sealed class WebhookSecretTests(PostgresFixture postgres) : CheckoutTest(postgres)
{
    [Fact]
    public async Task Webhook_ProviderWithoutSecret_ReturnsNotFound()
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/fake");

        using var response = await Host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Start_ShortWebhookSecret_FailsNamingTheSetting()
    {
        var settings = Settings();
        settings["Billing:Providers:Fake:WebhookSecret"] = "too-short";

        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => ApiHost.StartAsync(settings));

        Assert.Contains("Billing:Providers:Fake:WebhookSecret", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("too-short", error.Message, StringComparison.Ordinal);
    }
}
