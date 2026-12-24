namespace Billing.Application;

public interface IResult<TSelf> where TSelf : IResult<TSelf>
{
    static abstract TSelf FromFailure(Failure failure);

    bool IsFailure { get; }
}
