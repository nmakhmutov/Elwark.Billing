using System.Net;
using System.Text.Json;
using Billing.Api.Errors;
using Billing.Application;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Common.V1;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Hosting;

public sealed class ErrorsTests
{
    [Theory]
    [InlineData("/probe/failure", HttpStatusCode.InternalServerError, "internal")]
    [InlineData("/unknown", HttpStatusCode.NotFound, "not-found")]
    public async Task Get_HttpFailure_ReturnsSafeProblemDetails(string path, HttpStatusCode status, string code)
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetPublicAsync(path);

        Assert.Equal(status, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        using var problem = JsonDocument.Parse(body);
        Assert.Equal(code, problem.RootElement.GetProperty("code").GetString());
        Assert.NotEmpty(problem.RootElement.GetProperty("traceId").GetString()!);
        Assert.DoesNotContain("private-failure-value", body);
    }

    [Fact]
    public async Task ListReceipts_ApplicationFailure_ReturnsDetailTrailer()
    {
        await using var host = await ApiHost.StartAsync();
        host.Behavior.Invoke = context => throw new Failure.ConcurrentUpdate().ToRpcException(context);

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(TestTokens.Machine()));

        Assert.Equal(StatusCode.Aborted, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("CONCURRENT_UPDATE", detail.Code);
        Assert.NotEmpty(detail.TraceId);
    }

    [Fact]
    public async Task ListReceipts_UnexpectedException_ReturnsSafeInternal()
    {
        await using var host = await ApiHost.StartAsync();
        host.Behavior.Invoke = _ => throw new InvalidOperationException("private-failure-value");

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(TestTokens.Machine()));

        Assert.Equal(StatusCode.Internal, error.StatusCode);
        Assert.DoesNotContain("private-failure-value", error.Status.Detail);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("INTERNAL", detail.Code);
    }

    [Fact]
    public async Task ListReceipts_RejectedToken_ReturnsUnauthenticatedDetail()
    {
        await using var host = await ApiHost.StartAsync();
        var token = TestTokens.Machine();
        token.Audience = "folio-admin";

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(token));

        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("UNAUTHENTICATED", detail.Code);
    }
}
