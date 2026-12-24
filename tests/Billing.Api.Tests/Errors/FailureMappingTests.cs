using Billing.Api.Errors;
using Billing.Application;
using Grpc.Core;
using Microsoft.AspNetCore.Http;

namespace Billing.Api.Tests.Errors;

public sealed class FailureMappingTests
{
    public static TheoryData<FailureKind, int, StatusCode> Kinds => new()
    {
        { new FailureKind.Invalid(), StatusCodes.Status400BadRequest, StatusCode.InvalidArgument },
        { new FailureKind.Conflicting(), StatusCodes.Status409Conflict, StatusCode.Aborted },
        { new FailureKind.Precondition(), StatusCodes.Status409Conflict, StatusCode.FailedPrecondition },
        { new FailureKind.Duplicate(), StatusCodes.Status409Conflict, StatusCode.AlreadyExists },
        { new FailureKind.Missing(), StatusCodes.Status404NotFound, StatusCode.NotFound },
        { new FailureKind.Forbidden(), StatusCodes.Status403Forbidden, StatusCode.PermissionDenied },
        { new FailureKind.Unavailable(), StatusCodes.Status503ServiceUnavailable, StatusCode.Unavailable }
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ToHttpStatus_FailureKind_ReturnsMappedStatus(FailureKind kind, int http, StatusCode _)
    {
        var status = kind.ToHttpStatus();

        Assert.Equal(http, status);
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void ToGrpcStatus_FailureKind_ReturnsMappedStatus(FailureKind kind, int _, StatusCode grpc)
    {
        var status = kind.ToGrpcStatus();

        Assert.Equal(grpc, status);
    }

    [Fact]
    public void ToProblemDetails_ValidationFailure_CarriesCodeAndSafeViolations()
    {
        var failure = new Failure.Validation("validation-failed", [new ValidationError("Sku", "NotEmptyValidator")]);

        var problem = failure.ToProblemDetails();

        Assert.Equal("validation-failed", problem.Extensions["code"]);
        Assert.Equal(StatusCodes.Status400BadRequest, problem.Status);
        var violations = Assert.IsType<ValidationViolation[]>(problem.Extensions["violations"]);
        Assert.Equal(new ValidationViolation("Sku", "NotEmptyValidator"), Assert.Single(violations));
    }
}
