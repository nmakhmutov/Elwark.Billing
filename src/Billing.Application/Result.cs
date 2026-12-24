namespace Billing.Application;

public union Result<T>(Success<T>, Failure) : IResult<Result<T>>
{
    static Result<T> IResult<Result<T>>.FromFailure(Failure failure) => failure;

    public bool IsFailure => this switch
    {
        Success<T> => false,
        Failure => true,
        null => throw new InvalidOperationException("The result is uninitialized.")
    };

    public TResult Match<TResult>(Func<T, TResult> success, Func<Failure, TResult> failure) => this switch
    {
        Success<T> value => success(value.Value),
        Failure error => failure(error),
        null => throw new InvalidOperationException("The result is uninitialized.")
    };

    public Result<TResult> Map<TResult>(Func<T, TResult> map) =>
        Match<Result<TResult>>(value => new Success<TResult>(map(value)), error => error);

    public Result<TResult> Bind<TResult>(Func<T, Result<TResult>> bind) =>
        Match<Result<TResult>>(bind, error => error);
}
