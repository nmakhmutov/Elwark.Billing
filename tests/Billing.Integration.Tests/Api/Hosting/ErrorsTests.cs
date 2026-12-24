using System.Net;
using System.Text.Json;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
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
    public async Task GetReceipt_ApplicationFailure_ReturnsDetailTrailer()
    {
        await using var host = await ApiHost.StartAsync(configureServices: StubReceiptReader.Register());
        var request = new GetReceiptRequest
        {
            AccountId = new AccountId { Value = 42 },
            ReceiptId = ReceiptId.From(new Billing.Domain.OrderId(Guid.CreateVersion7()))
        };

        var error = await Assert.ThrowsAsync<RpcException>(
            () => host.GetReceiptAsync(TestTokens.Machine(), request)
        );

        Assert.Equal(StatusCode.NotFound, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("RECEIPT_NOT_FOUND", detail.Code);
        Assert.NotEmpty(detail.TraceId);
    }

    [Fact]
    public async Task ListReceipts_UnexpectedException_ReturnsSafeInternal()
    {
        var failure = new InvalidOperationException("private-failure-value");
        await using var host = await ApiHost.StartAsync(configureServices: StubReceiptReader.Register(failure));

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
