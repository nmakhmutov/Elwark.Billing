using Microsoft.Extensions.Options;

namespace Billing.Api.Errors;

internal sealed class BillingProblemDetailsWriter(IOptions<ProblemDetailsOptions> options) : IProblemDetailsWriter
{
    internal const string ContentType = "application/problem+json";

    public bool CanWrite(ProblemDetailsContext context) => true;

    public ValueTask WriteAsync(ProblemDetailsContext context)
    {
        var http = context.HttpContext;
        context.ProblemDetails.Complete(http);
        var result = TypedResults.Problem(context.ProblemDetails);
        var problem = result.ProblemDetails;
        options.Value.CustomizeProblemDetails?.Invoke(context);
        http.Response.StatusCode = problem.Status!.Value;

        return new ValueTask(
            http.Response.WriteAsJsonAsync(problem, options: null, contentType: ContentType, http.RequestAborted)
        );
    }
}
