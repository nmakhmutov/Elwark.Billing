using System.Buffers;
using System.Globalization;
using System.IO.Pipelines;
using Billing.Api.Configuration;
using Billing.Api.Errors;
using Billing.Api.Hosting;
using Billing.Application.Payments.AcceptProviderEvent;
using Billing.Application.Providers;
using Billing.Domain;
using Billing.Domain.Extensions;
using Mediator;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace Billing.Api.Endpoints.Webhooks;

internal static class PaymentWebhookEndpoints
{
    private const int RetryAfterSeconds = 60;

    extension(WebApplication app)
    {
        internal void MapPaymentWebhooks()
        {
            var limits = app.Services.GetRequiredService<IOptions<RequestLimitOptions>>().Value;
            app.MapPost("/webhooks/{provider}", ReceiveAsync)
                .AllowAnonymous()
                .RequireRateLimiting(RateLimitPolicies.Webhook)
                .WithRequestTimeout(RequestTimeoutPolicies.Webhook)
                .WithMetadata(new RequestSizeLimitAttribute(limits.WebhookBodyBytes));
        }
    }

    private static async Task<IResult> ReceiveAsync(
        string provider,
        HttpContext context,
        [FromServices] IEnumerable<IPaymentWebhook> webhooks,
        [FromServices] WebhookAdmission admission,
        [FromServices] IOptions<RequestLimitOptions> limits,
        [FromServices] IOptions<TimeoutOptions> timeouts,
        [FromServices] TimeProvider clock,
        [FromServices] ISender sender,
        CancellationToken cancellationToken
    )
    {
        ProviderId? requested = provider.IsNotEmpty ? new ProviderId(provider) : null;
        var webhook = webhooks.SingleOrDefault(candidate => candidate.IsConfigured && candidate.Id == requested);
        if (webhook is null)
            return StatusCodes.Status404NotFound.ToProblem();

        PaymentWebhookResult verified;
        var uploadBudget = TimeSpan.FromSeconds(timeouts.Value.WebhookBodySeconds);
        using var deadline = new CancellationTokenSource(uploadBudget, clock);
        using var reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
        using (var network = admission.EnterNetwork(context.GetClientNetwork()))
        {
            if (!network.IsAcquired)
                return Busy(context, StatusCodes.Status429TooManyRequests);

            using var upload = admission.EnterUpload();
            if (!upload.IsAcquired)
                return Busy(context, StatusCodes.Status503ServiceUnavailable);

            byte[]? body;
            try
            {
                body = await context.Request.BodyReader.ReadWithinAsync(limits.Value.WebhookBodyBytes, reading.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                return StatusCodes.Status408RequestTimeout.ToProblem();
            }

            if (body is null)
                return StatusCodes.Status413RequestEntityTooLarge.ToProblem();

            var headers = context.Request.Headers.ToDictionary(
                header => header.Key,
                header => header.Value.ToString(),
                StringComparer.OrdinalIgnoreCase
            );
            verified = webhook.Verify(new PaymentWebhookDelivery(headers, body));
        }

        if (verified is not PaymentWebhookResult.Verified { Notification: var notification })
            return verified is PaymentWebhookResult.Malformed
                ? StatusCodes.Status400BadRequest.ToProblem()
                : StatusCodes.Status401Unauthorized.ToProblem();

        using var processing = admission.EnterEvent();
        if (!processing.IsAcquired)
            return Busy(context, StatusCodes.Status503ServiceUnavailable);

        var command = new AcceptProviderEventCommand(webhook.Id, notification);
        var accepted = await sender.Send(command, cancellationToken);

        return accepted.Match(_ => Results.Ok(), failure => failure.ToProblem());
    }

    private static IResult Busy(HttpContext context, int status)
    {
        context.Response.Headers.RetryAfter = RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        return status.ToProblem();
    }

    extension(PipeReader reader)
    {
        private async Task<byte[]?> ReadWithinAsync(int limit, CancellationToken cancellationToken)
        {
            var read = await reader.ReadAtLeastAsync(limit + 1, cancellationToken);
            var body = read.Buffer.Length > limit ? null : read.Buffer.ToArray();
            reader.AdvanceTo(read.Buffer.End);

            return body;
        }
    }
}
