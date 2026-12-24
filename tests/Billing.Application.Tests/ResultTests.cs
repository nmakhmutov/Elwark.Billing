using FluentValidation.Results;
using Xunit;

namespace Billing.Application.Tests;

public sealed class ResultTests
{
    [Fact]
    public void Match_NullPayload_PreservesSuccessfulAbsence()
    {
        Result<string?> result = new Success<string?>(null);

        Assert.False(result.IsFailure);
        Assert.Null(result.Match(value => value, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void MapAndBind_Success_TransformsValue()
    {
        Result<int> original = new Success<int>(2);
        var result = original.Map(value => value * 3).Bind<string>(value => new Success<string>(value.ToString()));

        Assert.Equal("6", Assert.IsType<Success<string>>(result.Value).Value);
    }

    [Fact]
    public void MapAndBind_Failure_PreservesItWithoutInvokingCallbacks()
    {
        var failure = Failure.Validation.Create([new ValidationFailure("Name", "private-test-marker")]);
        Result<int> result = failure;

        Assert.True(result.IsFailure);
        Assert.Same(failure, result.Map<int>(_ => throw new InvalidOperationException()).Value);
        Assert.Same(failure, result.Bind<int>(_ => throw new InvalidOperationException()).Value);
    }

    [Fact]
    public void Match_UninitializedResult_Throws()
    {
        var result = default(Result<int>);
        Assert.Throws<InvalidOperationException>(() => result.IsFailure);
        Assert.Throws<InvalidOperationException>(() => result.Match(value => value, _ => 0));
    }
}
