using FluentValidation;
using Mediator;

namespace Billing.Application;

internal sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : IMessage
{
    public async ValueTask<TResponse> Handle(
        TRequest request,
        MessageHandlerDelegate<TRequest, TResponse> next,
        CancellationToken ct
    )
    {
        foreach (var validator in validators)
            await validator.ValidateAndThrowAsync(request, ct);

        var response = await next(request, ct);

        return response;
    }
}
