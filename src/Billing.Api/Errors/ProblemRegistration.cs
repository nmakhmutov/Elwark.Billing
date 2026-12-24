using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Billing.Api.Errors;

internal static class ProblemRegistration
{
    extension(IServiceCollection services)
    {
        internal void AddProblems()
        {
            services.TryAddEnumerable(
                ServiceDescriptor.Singleton<IProblemDetailsWriter, BillingProblemDetailsWriter>()
            );
            services.AddProblemDetails();
            services.AddExceptionHandler<BillingExceptionHandler>();
        }
    }

    extension(WebApplication app)
    {
        internal void UseProblems()
        {
            var problems = app.Services.GetRequiredService<IProblemDetailsService>();
            app.UseStatusCodePages(status =>
            {
                var http = status.HttpContext;
                if (http.RequestAborted.IsCancellationRequested)
                    return Task.CompletedTask;

                return problems.WriteAsync(
                    new ProblemDetailsContext
                    {
                        HttpContext = http,
                        ProblemDetails = http.Response.StatusCode.ToProblemDetails()
                    }
                ).AsTask();
            });
            app.UseExceptionHandler(new ExceptionHandlerOptions
            {
                SuppressDiagnosticsCallback = _ => true,
                StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
                    ? badRequest.StatusCode
                    : StatusCodes.Status500InternalServerError
            });
        }
    }
}
