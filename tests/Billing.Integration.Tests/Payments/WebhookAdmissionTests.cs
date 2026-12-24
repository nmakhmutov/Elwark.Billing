using System.Globalization;
using System.Net;
using Billing.Integration.Tests.Support;

namespace Billing.Integration.Tests.Payments;

public sealed class WebhookAdmissionTests(PostgresFixture postgres) : PaymentTest(postgres)
{
    private const string Unsigned = "unsigned";
    private static readonly TimeSpan BodyBudget = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(20);

    private protected override Dictionary<string, string?> Settings()
    {
        var settings = base.Settings();
        settings["RequestLimit:WebhookUploadsPerNetwork"] = "1";
        settings["RequestLimit:WebhookEvents"] = "1";

        return settings;
    }

    [Fact]
    public async Task Webhook_NetworkAlreadyUploading_ReturnsTooManyRequests()
    {
        using var abort = new CancellationTokenSource();
        var upload = await StartStalledUploadAsync(abort.Token);

        var status = await PollAsync(HttpStatusCode.TooManyRequests);

        Assert.Equal(HttpStatusCode.TooManyRequests, status);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload.Response);
    }

    [Fact]
    public async Task Webhook_CancelledUpload_ReleasesAdmissionSlot()
    {
        using var abort = new CancellationTokenSource();
        var upload = await StartStalledUploadAsync(abort.Token);
        await PollAsync(HttpStatusCode.TooManyRequests);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload.Response);

        var status = await PollAsync(HttpStatusCode.Unauthorized);

        Assert.Equal(HttpStatusCode.Unauthorized, status);
    }

    [Fact]
    public async Task Webhook_StalledUpload_TimesOutAndReleasesTheSlot()
    {
        using var abort = new CancellationTokenSource();
        var upload = await StartStalledUploadAsync(abort.Token);
        await PollAsync(HttpStatusCode.TooManyRequests);

        Clock.Advance(BodyBudget);

        Assert.Equal(HttpStatusCode.Unauthorized, await PollAsync(HttpStatusCode.Unauthorized));
        await WaitUntilAnsweredAsync(HttpStatusCode.RequestTimeout);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload.Response);
    }

    [Fact]
    public async Task Webhook_EveryProcessingSlotTaken_ReturnsServiceUnavailable()
    {
        var checkout = await OpenAsync();
        await using var blocker = await HoldOrderAsync();
        var first = DeliverAsync(Paid(checkout));
        await Postgres.WaitUntilBlockedAsync(1);

        var second = await DeliverAsync(Paid(checkout, "paid-2"));
        await blocker.CommitAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, second);
        Assert.Equal(HttpStatusCode.OK, await first);
        Assert.Single(await EventsAsync());
    }

    private async Task<StalledUpload> StartStalledUploadAsync(CancellationToken cancellationToken)
    {
        var content = new StalledContent();
        var request = new HttpRequestMessage(HttpMethod.Post, WebhookPath) { Content = content };
        request.Headers.ExpectContinue = true;
        var response = Host.SendAbortableAsync(request, cancellationToken);
        await content.Sending.WaitAsync(Patience, TestContext.Current.CancellationToken);

        return new StalledUpload(response);
    }

    private async Task WaitUntilAnsweredAsync(HttpStatusCode status)
    {
        using var bound = new CancellationTokenSource(Patience);
        var code = ((int)status).ToString(CultureInfo.InvariantCulture);
        while (!Host.Log.Events.Any(entry => entry.Properties.TryGetValue("StatusCode", out var logged)
            && logged.ToString() == code))
            await Task.Delay(PollInterval, bound.Token);
    }

    private async Task<HttpStatusCode> PollAsync(HttpStatusCode expected)
    {
        using var bound = new CancellationTokenSource(Patience);
        while (true)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, WebhookPath)
            {
                Content = new StringContent(Unsigned)
            };
            using var response = await Host.SendAbortableAsync(request, bound.Token);
            if (response.StatusCode == expected)
                return response.StatusCode;

            await Task.Delay(PollInterval, bound.Token);
        }
    }

    private sealed record StalledUpload(Task<HttpResponseMessage> Response);
}
