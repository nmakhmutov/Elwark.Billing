namespace Billing.Application.Tests.Support;

internal static class ResultExtensions
{
    extension<T>(Result<T> result)
    {
        internal T Value() =>
            result.Match(value => value, failure => throw new InvalidOperationException(failure.Code));

        internal Failure Failure() =>
            result.Match(_ => throw new InvalidOperationException("The result succeeded."), failure => failure);
    }
}
