using FluentValidation.Results;

namespace Billing.Application;

public closed record Failure(FailureKind Kind, string Code)
{
    public sealed record Validation(string Code, IReadOnlyList<ValidationError> Errors)
        : Failure(new FailureKind.Invalid(), Code)
    {
        public static Validation Create(IReadOnlyList<ValidationFailure> errors)
        {
            var details = errors
                .Select(error => new ValidationError(error.PropertyName, error.ErrorCode))
                .ToArray();

            return new Validation(errors.ToFailure().Code, Array.AsReadOnly(details));
        }
    }

    public sealed record Invalid(string Code) : Failure(new FailureKind.Invalid(), Code)
    {
        public static Invalid ValidationFailed() =>
            new("validation-failed");
    }

    public sealed record ConcurrentUpdate() : Failure(new FailureKind.Conflicting(), "concurrent-update");
}
