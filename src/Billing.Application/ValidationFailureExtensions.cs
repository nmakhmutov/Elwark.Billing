using FluentValidation.Results;

namespace Billing.Application;

public static class ValidationFailureExtensions
{
    extension(IEnumerable<ValidationFailure> errors)
    {
        public Failure ToFailure() =>
            errors
                .Select(error => error.CustomState)
                .OfType<Failure>()
                .FirstOrDefault()
            ?? Failure.Invalid.ValidationFailed();
    }
}
