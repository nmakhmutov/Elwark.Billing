namespace Billing.Api.Hosting;

internal sealed class ProbeLimitMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, ProbeLimiter limiter)
    {
        var probe = context.Request.Path.ProbeRoute;
        if (probe is null)
        {
            await next(context);

            return;
        }

        using var lease = limiter.AttemptAcquire(probe);
        if (!lease.IsAcquired)
        {
            context.Features.Set(new ProbeBudgetExhausted());
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            context.Response.ContentType = "text/plain";
            await context.Response.WriteAsync("Unhealthy", context.RequestAborted);

            return;
        }

        await next(context);
    }
}
