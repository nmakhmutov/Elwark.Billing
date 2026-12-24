using Billing.Api.Errors;
using Billing.Api.Tests.Support;
using Billing.Application;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace Billing.Api.Tests.Errors;

public sealed class GrpcErrorInterceptorTests
{
    private const string TraceId = "trace-1";
    private const int MaximumFields = 16;

    [Fact]
    public async Task ServerStreamingServerHandler_UnexpectedException_ReturnsSafeInternalDetail()
    {
        var interceptor = new GrpcErrorInterceptor(NullLogger<GrpcErrorInterceptor>.Instance);
        var context = new TestCallContext(TraceId);

        var error = await Assert.ThrowsAnyAsync<RpcException>(() => interceptor.ServerStreamingServerHandler<
            string, string
        >("", null!, context, (_, _, _) => throw new InvalidOperationException("private-value")));

        Assert.Equal(StatusCode.Internal, error.StatusCode);
        Assert.DoesNotContain("private-value", error.Status.Detail);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes(ErrorDetail.TrailerName));
        Assert.Equal("INTERNAL", detail.Code);
        Assert.Equal(TraceId, detail.TraceId);
    }

    [Fact]
    public async Task ClientStreamingServerHandler_ApplicationFailure_KeepsFailureCode()
    {
        var interceptor = new GrpcErrorInterceptor(NullLogger<GrpcErrorInterceptor>.Instance);
        var context = new TestCallContext(TraceId);

        var error = await Assert.ThrowsAnyAsync<RpcException>(() => interceptor.ClientStreamingServerHandler<
            string, string
        >(null!, context, (_, call) => throw new Failure.ConcurrentUpdate().ToRpcException(call)));

        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes(ErrorDetail.TrailerName));
        Assert.Equal("CONCURRENT_UPDATE", detail.Code);
        Assert.Equal(StatusCode.Aborted, error.StatusCode);
    }

    [Fact]
    public async Task DuplexStreamingServerHandler_CancelledCall_ReturnsCancelled()
    {
        var interceptor = new GrpcErrorInterceptor(NullLogger<GrpcErrorInterceptor>.Instance);
        var context = new TestCallContext(TraceId, new CancellationToken(true));

        var error = await Assert.ThrowsAnyAsync<RpcException>(() => interceptor.DuplexStreamingServerHandler<
            string, string
        >(null!, null!, context, (_, _, _) => throw new OperationCanceledException()));

        Assert.Equal(StatusCode.Cancelled, error.StatusCode);
    }

    [Fact]
    public void ToRpcException_TooManyViolations_KeepsSixteenFields()
    {
        var errors = Enumerable
            .Range(0, MaximumFields + 1)
            .Select(index => new ValidationError($"Field{index}", "NotEmptyValidator"))
            .ToArray();
        var failure = new Failure.Validation("validation-failed", errors);

        var error = failure.ToRpcException(new TestCallContext(TraceId));

        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes(ErrorDetail.TrailerName));
        Assert.Equal("VALIDATION_FAILED", detail.Code);
        Assert.Equal(MaximumFields, detail.Violations.Count);
    }
}
