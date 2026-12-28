using System.Net;
using System.Net.Http.Headers;
using Billing.Worker.Security;
using Billing.Worker.Tests.Support;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Worker.Tests;

public sealed class MachineTokenProviderTests : IDisposable
{
    private const string FreshToken = "fresh.payload.signature";
    private const string UnsafeToken = "unsafe token";
    private const string BasicType = "Basic";
    private const string ExpectedForm =
        "grant_type=client_credentials&client_id=elwark.billing.worker"
        + $"&client_secret={WorkerServices.ClientSecret}&scope=billing.maintenance";

    private const string InvalidResponseMessage = "The maintenance token response was invalid.";
    private const int RefreshMarginSeconds = 30;

    private static readonly TimeSpan CancellationTimeout = TimeSpan.FromSeconds(10);

    private readonly FakeTimeProvider _clock = new();
    private readonly TokenEndpointHandler _endpoint = new();
    private readonly List<ServiceProvider> _providers = [];

    public void Dispose() =>
        _providers.ForEach(provider => provider.Dispose());

    [Fact]
    public async Task GetAsync_FirstCall_PostsClientCredentialsForm()
    {
        var tokens = Create(_endpoint);

        await tokens.GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, _endpoint.LastMethod);
        Assert.Equal(new Uri(WorkerServices.TokenEndpoint), _endpoint.LastUri);
        Assert.Equal(ExpectedForm, _endpoint.LastBody);
    }

    [Fact]
    public async Task GetAsync_ConcurrentCalls_RequestsOneToken()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _endpoint.Gate = gate.Task;
        var tokens = Create(_endpoint);
        var first = tokens.GetAsync(TestContext.Current.CancellationToken);
        var second = tokens.GetAsync(TestContext.Current.CancellationToken);

        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, _endpoint.Requests);
    }

    [Fact]
    public async Task GetAsync_RefreshMarginReached_RequestsFreshToken()
    {
        var tokens = Create(_endpoint);
        await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Token = FreshToken;
        _clock.Advance(TimeSpan.FromSeconds(TokenEndpointHandler.LifetimeSeconds - RefreshMarginSeconds));

        var result = await tokens.GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FreshToken, result);
        Assert.Equal(2, _endpoint.Requests);
    }

    [Fact]
    public async Task GetAsync_ConcurrentCallsOnStaleToken_RequestsOneRenewal()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tokens = Create(_endpoint);
        await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Gate = gate.Task;
        _clock.Advance(TimeSpan.FromSeconds(TokenEndpointHandler.LifetimeSeconds - RefreshMarginSeconds));
        var first = tokens.GetAsync(TestContext.Current.CancellationToken);
        var second = tokens.GetAsync(TestContext.Current.CancellationToken);

        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(2, _endpoint.Requests);
    }

    [Fact]
    public async Task GetAsync_RenewalFails_ThrowsWithTheStatus()
    {
        var tokens = Create(_endpoint);
        await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Status = HttpStatusCode.ServiceUnavailable;
        _clock.Advance(TimeSpan.FromSeconds(TokenEndpointHandler.LifetimeSeconds - RefreshMarginSeconds));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(TestContext.Current.CancellationToken)
        );

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
    }

    [Fact]
    public async Task GetAsync_AfterAFailedRenewal_RequestsAFreshToken()
    {
        var tokens = Create(_endpoint);
        await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Status = HttpStatusCode.ServiceUnavailable;
        _clock.Advance(TimeSpan.FromSeconds(TokenEndpointHandler.LifetimeSeconds - RefreshMarginSeconds));
        await Assert.ThrowsAsync<HttpRequestException>(() => tokens.GetAsync(TestContext.Current.CancellationToken));
        _endpoint.Status = HttpStatusCode.OK;
        _endpoint.Token = FreshToken;

        var result = await tokens.GetAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FreshToken, result);
    }

    [Fact]
    public async Task GetAsync_OneCallerCancelsInFlight_TheOtherStillGetsTheToken()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _endpoint.Gate = gate.Task;
        var tokens = Create(_endpoint);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var cancelled = tokens.GetAsync(caller.Token);
        var waiting = tokens.GetAsync(TestContext.Current.CancellationToken);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        gate.SetResult();
        var result = await waiting;

        Assert.Equal(TokenEndpointHandler.AccessToken, result);
        Assert.Equal(1, _endpoint.Requests);
    }

    [Fact]
    public async Task EvictAsync_CallerCancelsDuringPeek_OnlyCancelsTheWait()
    {
        using var services = new WorkerServices().Build();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cache = new GatedCache(services.GetRequiredService<HybridCache>(), gate.Task);
        using var tokens = ActivatorUtilities.CreateInstance<MachineTokenProvider>(services, cache);
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var eviction = tokens.EvictAsync(TokenEndpointHandler.AccessToken, caller.Token);

        await caller.CancelAsync();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                eviction.WaitAsync(CancellationTimeout, TestContext.Current.CancellationToken)
            );
            Assert.False(cache.Read.IsCompleted);
        }
        finally
        {
            gate.SetResult();
        }

        await cache.Read;
    }

    [Fact]
    public async Task EvictAsync_CachedTokenRejected_NextCallRequestsANewOne()
    {
        var tokens = Create(_endpoint);
        var rejected = await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Token = FreshToken;

        await tokens.EvictAsync(rejected, TestContext.Current.CancellationToken);

        Assert.Equal(FreshToken, await tokens.GetAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task EvictAsync_NewerTokenCached_KeepsIt()
    {
        var tokens = Create(_endpoint);
        var rejected = await tokens.GetAsync(TestContext.Current.CancellationToken);
        _endpoint.Token = FreshToken;
        _clock.Advance(TimeSpan.FromSeconds(TokenEndpointHandler.LifetimeSeconds - RefreshMarginSeconds));
        await tokens.GetAsync(TestContext.Current.CancellationToken);

        await tokens.EvictAsync(rejected, TestContext.Current.CancellationToken);

        Assert.Equal(FreshToken, await tokens.GetAsync(TestContext.Current.CancellationToken));
        Assert.Equal(2, _endpoint.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, null)]
    [InlineData(HttpStatusCode.OK, "16")]
    public async Task SendAsync_Unauthenticated_EvictsTheTokenWithoutRetrying(HttpStatusCode status, string? grpc)
    {
        var api = new ApiResponse(status, grpc);
        var tokens = Create(_endpoint);
        using var handler = new MachineTokenHandler(tokens) { InnerHandler = api };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(
            new Uri(WorkerServices.MaintenanceEndpoint),
            TestContext.Current.CancellationToken
        );

        await tokens.GetAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, api.Requests);
        Assert.Equal(2, _endpoint.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, null)]
    [InlineData(HttpStatusCode.OK, "7")]
    public async Task SendAsync_OtherRefusal_KeepsTheToken(HttpStatusCode status, string? grpc)
    {
        var tokens = Create(_endpoint);
        using var handler = new MachineTokenHandler(tokens) { InnerHandler = new ApiResponse(status, grpc) };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(
            new Uri(WorkerServices.MaintenanceEndpoint),
            TestContext.Current.CancellationToken
        );

        await tokens.GetAsync(TestContext.Current.CancellationToken);
        Assert.Equal(1, _endpoint.Requests);
    }

    [Theory]
    [InlineData("", TokenEndpointHandler.BearerType, TokenEndpointHandler.LifetimeSeconds)]
    [InlineData(UnsafeToken, TokenEndpointHandler.BearerType, TokenEndpointHandler.LifetimeSeconds)]
    [InlineData(TokenEndpointHandler.AccessToken, BasicType, TokenEndpointHandler.LifetimeSeconds)]
    [InlineData(TokenEndpointHandler.AccessToken, TokenEndpointHandler.BearerType, 0)]
    public async Task GetAsync_InvalidToken_RejectsWithoutLeakingSecrets(string value, string type, long lifetime)
    {
        var tokens = Create(new TokenEndpointHandler { Token = value, TokenType = type, Lifetime = lifetime });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(TestContext.Current.CancellationToken)
        );

        Assert.Equal(InvalidResponseMessage, error.Message);
        Assert.DoesNotContain(WorkerServices.ClientSecret, error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("private-response-body")]
    [InlineData("")]
    public async Task GetAsync_BodyIsNotJson_RejectsWithoutTheBody(string body)
    {
        var tokens = Create(new TokenEndpointHandler { RawBody = body });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(TestContext.Current.CancellationToken)
        );

        Assert.Equal(InvalidResponseMessage, error.Message);
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetAsync_TokenEndpointRejects_ThrowsWithStatusAndWithoutSecrets(HttpStatusCode status)
    {
        var tokens = Create(new TokenEndpointHandler { Status = status });

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(TestContext.Current.CancellationToken)
        );

        Assert.Equal(status, error.StatusCode);
        Assert.DoesNotContain(WorkerServices.ClientSecret, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SendAsync_WithToken_AddsBearerHeader()
    {
        var capture = new HeaderCapture();
        using var handler = new MachineTokenHandler(Create(_endpoint)) { InnerHandler = capture };
        using var client = new HttpClient(handler);

        using var response = await client.GetAsync(
            new Uri(WorkerServices.MaintenanceEndpoint),
            TestContext.Current.CancellationToken
        );

        Assert.Equal(
            new AuthenticationHeaderValue(TokenEndpointHandler.BearerType, TokenEndpointHandler.AccessToken),
            capture.Authorization
        );
    }

    private MachineTokenProvider Create(HttpMessageHandler endpoint)
    {
        var builder = new WorkerServices().WithTokenEndpoint(endpoint).WithClock(_clock);
        var provider = builder.Build();
        _providers.Add(provider);

        return provider.GetRequiredService<MachineTokenProvider>();
    }

    private sealed class GatedCache(HybridCache inner, Task gate) : HybridCache
    {
        public Task Read { get; private set; } = Task.CompletedTask;

        public override ValueTask<T> GetOrCreateAsync<TState, T>(
            string key,
            TState state,
            Func<TState, CancellationToken, ValueTask<T>> factory,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        )
        {
            var read = PeekAsync<T>(cancellationToken);
            Read = read;

            return new ValueTask<T>(read);
        }

        private async Task<T> PeekAsync<T>(CancellationToken cancellationToken)
        {
            await gate.WaitAsync(cancellationToken);

            return default!;
        }

        public override ValueTask SetAsync<T>(
            string key,
            T value,
            HybridCacheEntryOptions? options = null,
            IEnumerable<string>? tags = null,
            CancellationToken cancellationToken = default
        ) => inner.SetAsync(key, value, options, tags, cancellationToken);

        public override ValueTask RemoveAsync(string key, CancellationToken cancellationToken = default) =>
            inner.RemoveAsync(key, cancellationToken);

        public override ValueTask RemoveByTagAsync(string tag, CancellationToken cancellationToken = default) =>
            inner.RemoveByTagAsync(tag, cancellationToken);
    }

    private sealed class ApiResponse(HttpStatusCode status, string? grpcStatus) : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Requests++;
            var response = new HttpResponseMessage(status);
            if (grpcStatus is not null)
                response.Headers.Add("grpc-status", grpcStatus);

            return Task.FromResult(response);
        }
    }

    private sealed class HeaderCapture : HttpMessageHandler
    {
        public AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Authorization = request.Headers.Authorization;

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
