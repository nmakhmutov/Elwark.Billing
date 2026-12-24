using System.Net;
using System.Security.Authentication;
using System.Text;
using Billing.Infrastructure.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Billing.Infrastructure.Tests.Security;

public sealed class MachineTokenProviderTests
{
    private const string Folio = "folio.billing-events.receive";
    private const string Fit = "fit.billing-events.receive";
    private const string FirstToken = "header.payload.signature-1";
    private const string SecondToken = "header.payload.signature-2";

    private const string Secret = "api-client-secret";
    private const string Endpoint = "https://identity.example.test/connect/token";
    private const string ExpectedForm =
        "grant_type=client_credentials&client_id=elwark.billing.api"
        + $"&client_secret={Secret}&scope={Folio}";

    private const string UnsafeToken = "unsafe token";
    private const string BearerType = "Bearer";
    private const string BasicType = "Basic";
    private const string PrivateBody = "private-response-body";
    private const string InvalidResponse = "The product token response was invalid.";
    private const int LifetimeSeconds = 300;

    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(LifetimeSeconds);

    private readonly FakeTimeProvider _clock = new();
    private readonly TokenHandler _endpoint = new();

    [Fact]
    public async Task GetAsync_SameScopeTwice_RequestsOneToken()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        var token = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal(FirstToken, token);
    }

    [Fact]
    public async Task GetAsync_AnotherScope_RequestsItsOwnToken()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        var token = await tokens.GetAsync(Fit, TestContext.Current.CancellationToken);

        Assert.Equal(SecondToken, token);
    }

    [Fact]
    public async Task GetAsync_ExpiredToken_RequestsANewOne()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        _clock.Advance(Lifetime);

        var token = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal(SecondToken, token);
    }

    [Fact]
    public async Task EvictAsync_CachedToken_RequestsANewOne()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        var rejected = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        await tokens.EvictAsync(Folio, rejected, TestContext.Current.CancellationToken);

        var token = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal(SecondToken, token);
    }

    [Fact]
    public async Task EvictAsync_AnotherToken_KeepsTheCachedOne()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        await tokens.EvictAsync(Folio, SecondToken, TestContext.Current.CancellationToken);

        var token = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal(FirstToken, token);
    }

    [Fact]
    public async Task GetAsync_FirstCall_PostsClientCredentialsFormOfTheScope()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();

        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal(HttpMethod.Post, _endpoint.LastMethod);
        Assert.Equal(new Uri(Endpoint), _endpoint.LastUri);
        Assert.Equal(ExpectedForm, _endpoint.LastBody);
    }

    [Fact]
    public async Task GetAsync_ConcurrentFirstCalls_RequestsOneToken()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        var gate = Hold();
        var first = tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        var second = tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(1, _endpoint.Requests);
    }

    [Fact]
    public async Task GetAsync_ConcurrentCallsOnStaleToken_RequestsOneRenewal()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        var gate = Hold();
        _clock.Advance(Lifetime);
        var first = tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        var second = tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        gate.SetResult();
        await Task.WhenAll(first, second);

        Assert.Equal(2, _endpoint.Requests);
    }

    [Fact]
    public async Task GetAsync_RenewalFails_ThrowsWithTheStatus()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        _endpoint.Status = HttpStatusCode.ServiceUnavailable;
        _clock.Advance(Lifetime);

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(Folio, TestContext.Current.CancellationToken)
        );

        Assert.Equal(HttpStatusCode.ServiceUnavailable, error.StatusCode);
    }

    [Fact]
    public async Task GetAsync_AfterAFailedRenewal_RequestsAFreshToken()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        _endpoint.Status = HttpStatusCode.ServiceUnavailable;
        _clock.Advance(Lifetime);
        await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(Folio, TestContext.Current.CancellationToken)
        );
        _endpoint.Status = HttpStatusCode.OK;

        var token = await tokens.GetAsync(Folio, TestContext.Current.CancellationToken);

        Assert.Equal("header.payload.signature-3", token);
    }

    [Fact]
    public async Task GetAsync_OneCallerCancelsInFlight_TheOtherStillGetsTheToken()
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        var gate = Hold();
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var cancelled = tokens.GetAsync(Folio, caller.Token);
        var waiting = tokens.GetAsync(Folio, TestContext.Current.CancellationToken);
        await caller.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);

        gate.SetResult();
        var token = await waiting;

        Assert.Equal(FirstToken, token);
        Assert.Equal(1, _endpoint.Requests);
    }

    [Theory]
    [InlineData("", BearerType, LifetimeSeconds)]
    [InlineData(UnsafeToken, BearerType, LifetimeSeconds)]
    [InlineData(FirstToken, BasicType, LifetimeSeconds)]
    [InlineData(FirstToken, BearerType, 0)]
    public async Task GetAsync_InvalidToken_RejectsWithoutLeakingSecrets(string value, string type, long lifetime)
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        _endpoint.RawBody = $$"""{"access_token":"{{value}}","token_type":"{{type}}","expires_in":{{lifetime}}}""";

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(Folio, TestContext.Current.CancellationToken)
        );

        Assert.Equal(InvalidResponse, error.Message);
        Assert.DoesNotContain(Secret, error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PrivateBody)]
    [InlineData("")]
    public async Task GetAsync_BodyIsNotJson_RejectsWithoutTheBody(string body)
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        _endpoint.RawBody = body;

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(Folio, TestContext.Current.CancellationToken)
        );

        Assert.Equal(InvalidResponse, error.Message);
        Assert.Null(error.InnerException);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task GetAsync_TokenEndpointRejects_ThrowsWithStatusAndWithoutSecrets(HttpStatusCode status)
    {
        await using var services = Build();
        var tokens = services.GetRequiredService<MachineTokenProvider>();
        _endpoint.Status = status;

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            tokens.GetAsync(Folio, TestContext.Current.CancellationToken)
        );

        Assert.Equal(status, error.StatusCode);
        Assert.DoesNotContain(Secret, error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddBillingMachineTokens_TokenClient_UsesTls13WithoutRedirectsOrProxy()
    {
        await using var services = Registrations().BuildServiceProvider();
        var pipeline = services.GetRequiredService<IHttpMessageHandlerFactory>()
            .CreateHandler(MachineTokenProvider.HttpClientName);

        var handler = Innermost(pipeline);

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.Equal(SslProtocols.Tls13, handler.SslOptions.EnabledSslProtocols);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
    }

    private TaskCompletionSource Hold()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _endpoint.Gate = gate.Task;

        return gate;
    }

    private static SocketsHttpHandler Innermost(HttpMessageHandler handler) =>
        handler is DelegatingHandler delegating
            ? Innermost(delegating.InnerHandler!)
            : (SocketsHttpHandler)handler;

    private ServiceProvider Build()
    {
        var services = Registrations();
        services.AddHttpClient(MachineTokenProvider.HttpClientName)
            .ConfigurePrimaryHttpMessageHandler(() => _endpoint);

        return services.BuildServiceProvider();
    }

    private ServiceCollection Registrations()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MachineTokens:Endpoint"] = Endpoint,
                ["MachineTokens:ClientSecret"] = Secret
            })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<TimeProvider>(_clock);
        services.AddBillingMachineTokens(_ => true);

        return services;
    }

    private sealed class TokenHandler : HttpMessageHandler
    {
        private int _issued;

        public int Requests => _issued;

        public HttpMethod? LastMethod { get; private set; }

        public Uri? LastUri { get; private set; }

        public string LastBody { get; private set; } = string.Empty;

        public Task? Gate { get; set; }

        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

        public string? RawBody { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var token = $"header.payload.signature-{Interlocked.Increment(ref _issued)}";
            LastMethod = request.Method;
            LastUri = request.RequestUri;
            LastBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            if (Gate is not null)
                await Gate;

            var body = RawBody
                ?? $$"""{"access_token":"{{token}}","token_type":"Bearer","expires_in":{{LifetimeSeconds}}}""";

            return new HttpResponseMessage(Status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
        }
    }
}
