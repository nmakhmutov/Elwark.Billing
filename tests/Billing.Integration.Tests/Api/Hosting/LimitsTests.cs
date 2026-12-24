using System.Net;
using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Integration.Tests.Api.Hosting;

public sealed class LimitsTests
{
    private const string FirstClient = "203.0.113.1";
    private const string SecondClient = "203.0.113.2";
    private const string FirstSubject = "1234";
    private const string SecondSubject = "5678";

    [Fact]
    public async Task Get_CheckoutBucketExhausted_ReturnsTooManyRequestsWithRetryAfter()
    {
        await using var host = await ApiHost.StartAsync(SingleCheckout());
        using var first = await host.GetPublicAsync("/probe/checkout");

        using var response = await host.GetPublicAsync("/probe/checkout");

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.NotNull(response.Headers.RetryAfter);
    }

    [Fact]
    public async Task Get_FakeCheckoutPageBucketExhausted_ReturnsTooManyRequests()
    {
        var settings = SingleCheckout();
        settings["Billing:Providers:Fake:Enabled"] = bool.TrueString;
        await using var host = await ApiHost.StartAsync(settings);
        var path = $"/fake-checkout/{Guid.Empty}";
        using var first = await host.GetPublicAsync(path);

        using var response = await host.GetPublicAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task ListReceipts_ReceiptsBucketExhausted_ReturnsResourceExhaustedWithDetail()
    {
        await using var host = await ApiHost.StartAsync(SingleReceipts(), StubReceiptReader.Register());
        await host.ReceiptsAsync(TestTokens.Machine());

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(TestTokens.Machine()));

        Assert.Equal(StatusCode.ResourceExhausted, error.StatusCode);
        var detail = ErrorDetail.Parser.ParseFrom(error.Trailers.GetValueBytes("elwark-error-bin"));
        Assert.Equal("RESOURCE_EXHAUSTED", detail.Code);
        Assert.True(detail.RetryAfterMs > 0);
    }

    [Fact]
    public async Task ListReceipts_GrpcBucketExhausted_UsesOwnBucket()
    {
        await using var host = await ApiHost.StartAsync(SingleGrpc(), StubReceiptReader.Register());
        await host.ReceiptsAsync(TestTokens.Machine());

        var response = await host.ReceiptsAsync(TestTokens.Machine());

        Assert.Empty(response.Receipts);
    }

    [Fact]
    public async Task ListOrders_SameDelegatedSubjectOverLimit_ReturnsResourceExhausted()
    {
        await using var host = await ApiHost.StartAsync(SingleGrpc());
        var first = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(Delegated(FirstSubject)));
        Assert.Equal(StatusCode.Unavailable, first.StatusCode);

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(Delegated(FirstSubject)));

        Assert.Equal(StatusCode.ResourceExhausted, error.StatusCode);
    }

    [Fact]
    public async Task ListOrders_OtherDelegatedSubject_UsesOwnBucket()
    {
        await using var host = await ApiHost.StartAsync(SingleGrpc());
        var first = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(Delegated(FirstSubject)));
        Assert.Equal(StatusCode.Unavailable, first.StatusCode);

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(Delegated(SecondSubject)));

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
    }

    [Fact]
    public async Task Get_DirectModeWithForwardedAddresses_SharesOneBucket()
    {
        await using var host = await ApiHost.StartAsync(SingleCheckout());
        using var first = await host.SendPublicAsync(Forwarded(FirstClient));

        using var response = await host.SendPublicAsync(Forwarded(SecondClient));

        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
    }

    [Fact]
    public async Task Get_TrustedProxyWithForwardedAddresses_PartitionsByClient()
    {
        var settings = SingleCheckout();
        settings["Ingress:Mode"] = "TrustedProxy";
        settings["Ingress:KnownProxies"] = "127.0.0.1";
        await using var host = await ApiHost.StartAsync(settings);
        using var first = await host.SendPublicAsync(Forwarded(FirstClient));

        using var response = await host.SendPublicAsync(Forwarded(SecondClient));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Post_BodyOverLimit_ReturnsPayloadTooLarge()
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["RequestLimit:HttpBodyBytes"] = "8"
        });
        var request = new HttpRequestMessage(HttpMethod.Post, "/probe/body")
        {
            Content = new ByteArrayContent(new byte[9])
        };

        using var response = await host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task ListReceipts_MessageOverLimit_ReturnsResourceExhaustedWithDetail()
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["RequestLimit:GrpcReceiveBytes"] = "1"
        });
        var request = ListReceiptsRequest.Parser.ParseFrom(new byte[] { 8, 1 });

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(TestTokens.Machine(), request));

        Assert.Equal(StatusCode.ResourceExhausted, error.StatusCode);
        Assert.NotNull(error.Trailers.GetValueBytes("elwark-error-bin"));
    }

    [Theory]
    [InlineData("/probe/slow", HttpStatusCode.RequestTimeout)]
    [InlineData("/probe/webhook", HttpStatusCode.ServiceUnavailable)]
    public async Task Get_RequestOverTimeout_ReturnsPolicyStatus(string path, HttpStatusCode expected)
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Timeout:HttpSeconds"] = "1",
            ["Timeout:WebhookSeconds"] = "1"
        });

        using var response = await host.GetPublicAsync(path);

        Assert.Equal(expected, response.StatusCode);
    }

    [Fact]
    public async Task GetReadyz_ProbeSlotBusy_ReturnsUnhealthy()
    {
        var check = new BlockingCheck();
        await using var host = await ApiHost.StartAsync(configureServices: services =>
            services.AddHealthChecks().AddCheck("blocking", check, tags: ["ready"])
        );
        var first = host.GetPublicAsync("/readyz");
        await check.Entered.WaitAsync(TestContext.Current.CancellationToken);

        using var response = await host.GetPublicAsync("/readyz");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("Unhealthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        check.Release();
        using var completed = await first;
    }

    private static Dictionary<string, string?> SingleCheckout() =>
        new()
        {
            ["RateLimit:Checkout:Burst"] = "1",
            ["RateLimit:Checkout:RequestsPerMinute"] = "1"
        };

    private static Dictionary<string, string?> SingleGrpc() =>
        new()
        {
            ["RateLimit:Grpc:Burst"] = "1",
            ["RateLimit:Grpc:RequestsPerMinute"] = "1"
        };

    private static Dictionary<string, string?> SingleReceipts() =>
        new()
        {
            ["RateLimit:Receipts:Burst"] = "1",
            ["RateLimit:Receipts:RequestsPerMinute"] = "1"
        };

    private static SecurityTokenDescriptor Delegated(string subject)
    {
        var token = TestTokens.Staff();
        token.Claims["sub"] = subject;

        return token;
    }

    private static HttpRequestMessage Forwarded(string address)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/probe/checkout");
        request.Headers.Add("X-Forwarded-For", address);

        return request;
    }

    private sealed class BlockingCheck : IHealthCheck
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task;

        public void Release() =>
            _release.SetResult();

        public async Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context,
            CancellationToken cancellationToken = default
        )
        {
            _entered.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken);

            return HealthCheckResult.Healthy();
        }
    }
}
