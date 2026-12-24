using Microsoft.AspNetCore.Mvc;

namespace Billing.Api.Errors;

internal sealed record ProblemResult(ProblemDetails Problem) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext)
    {
        httpContext.Response.StatusCode = Problem.Status ?? StatusCodes.Status500InternalServerError;
        var problems = httpContext.RequestServices.GetRequiredService<IProblemDetailsService>();

        return problems.WriteAsync(
            new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = Problem }
        ).AsTask();
    }
}
