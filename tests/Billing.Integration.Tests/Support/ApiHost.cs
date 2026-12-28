using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Billing.Api.Hosting;
using Billing.Infrastructure.Persistence;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Billing.Events.V1;
using Elwark.Contracts.Billing.Maintenance.V1;
using Elwark.Contracts.Billing.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Serilog.Core;
using ListOffersRequest = Elwark.Contracts.Billing.V1.ListOffersRequest;
using ListOffersResponse = Elwark.Contracts.Billing.V1.ListOffersResponse;
using WireAccountId = Elwark.Contracts.Common.V1.AccountId;

namespace Billing.Integration.Tests.Support;

internal sealed class ApiHost : IAsyncDisposable
{
    private const string Loopback = "http://127.0.0.1";
    private const int StartAttempts = 5;
    private const long ReceiptsAccount = 42;

    private readonly ECDsa _primary = ECDsa.Create(ECCurve.NamedCurves.nistP384);
    private readonly ECDsa _alternate = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private readonly HttpClient _http = new(new HttpClientHandler { AllowAutoRedirect = false });
    private readonly (int Public, int Grpc) _ports = FreePorts();
    private WebApplication _app = null!;
    private GrpcChannel _channel = null!;

    public ECDsaSecurityKey PrimaryKey => new(_primary) { KeyId = "current" };

    public SigningCredentials AlternateCredentials => new(AlternateKey, SecurityAlgorithms.EcdsaSha256);

    public Uri GrpcAddress => new($"{Loopback}:{_ports.Grpc}");

    public CollectingSink Log { get; } = new();

    private ECDsaSecurityKey AlternateKey => new(_alternate) { KeyId = "alternate" };

    public static async Task<ApiHost> StartAsync(
        Dictionary<string, string?>? settings = null,
        Action<IServiceCollection>? configureServices = null
    )
    {
        for (var attempt = 1; ; attempt++)
        {
            var host = new ApiHost();
            try
            {
                await host.InitializeAsync(settings ?? new Dictionary<string, string?>(), configureServices);

                return host;
            }
            catch (IOException exception)
                when (attempt < StartAttempts && exception.InnerException is AddressInUseException)
            {
                await host.DisposeAsync();
            }
        }
    }

    public Task StopAsync() => _app.StopAsync(TestContext.Current.CancellationToken);

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        _http.Dispose();
        await _app.DisposeAsync();
        _primary.Dispose();
        _alternate.Dispose();
    }

    public Task<HttpResponseMessage> SendPublicAsync(HttpRequestMessage request) =>
        SendAsync(_ports.Public, request, TestContext.Current.CancellationToken);

    public Task<HttpResponseMessage> SendAbortableAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken
    ) =>
        SendAsync(_ports.Public, request, cancellationToken);

    public AsyncServiceScope CreateScope() =>
        _app.Services.CreateAsyncScope();

    public Task<HttpResponseMessage> SendInternalAsync(HttpRequestMessage request)
    {
        request.Version = HttpVersion.Version20;
        request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;

        return SendAsync(_ports.Grpc, request, TestContext.Current.CancellationToken);
    }

    public Task<HttpResponseMessage> GetPublicAsync(string path) =>
        SendPublicAsync(new HttpRequestMessage(HttpMethod.Get, path));

    public Task<HttpResponseMessage> GetInternalAsync(string path) =>
        SendInternalAsync(new HttpRequestMessage(HttpMethod.Get, path));

    public Elwark.Contracts.Identity.Events.V1.AccountEventsReceiverService.AccountEventsReceiverServiceClient
        AccountEvents => new(_channel);

    public OperationsService.OperationsServiceClient Operations => new(_channel);

    public CallOptions Call(SecurityTokenDescriptor? token = null) =>
        new(token is null ? null : Headers(token), cancellationToken: TestContext.Current.CancellationToken);

    public Task<HandleBillingEventResponse> UnprotectedAsync(SecurityTokenDescriptor token) =>
        new BillingEventsService.BillingEventsServiceClient(_channel)
            .HandleBillingEventAsync(new HandleBillingEventRequest(), Call(token))
            .ResponseAsync;

    public Task<ListOrdersResponse> ReadAsync(SecurityTokenDescriptor token) =>
        Operations.ListOrdersAsync(new ListOrdersRequest(), Call(token)).ResponseAsync;

    public Task<Empty> WriteAsync(SecurityTokenDescriptor token) =>
        Operations
            .RefundOrderAsync(
                new RefundOrderRequest { OrderId = OrderId.From(new Billing.Domain.OrderId(Guid.CreateVersion7())) },
                Call(token)
            )
            .ResponseAsync;

    public Task<ListReceiptsResponse> ReceiptsAsync(
        SecurityTokenDescriptor token,
        ListReceiptsRequest? request = null
    ) =>
        new ReceiptsService.ReceiptsServiceClient(_channel).ListReceiptsAsync(
            request ?? new ListReceiptsRequest { AccountId = new WireAccountId { Value = ReceiptsAccount } },
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<GetReceiptResponse> GetReceiptAsync(SecurityTokenDescriptor token, GetReceiptRequest request) =>
        new ReceiptsService.ReceiptsServiceClient(_channel).GetReceiptAsync(
            request,
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public ReceiptsService.ReceiptsServiceClient AnonymousReceipts() =>
        new(_channel);

    public Task<ListOffersResponse> ListOffersAsync(SecurityTokenDescriptor token, ListOffersRequest request) =>
        new CheckoutService.CheckoutServiceClient(_channel).ListOffersAsync(
            request,
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<CreateCheckoutResponse> CreateCheckoutAsync(
        SecurityTokenDescriptor token,
        CreateCheckoutRequest request
    ) =>
        new CheckoutService.CheckoutServiceClient(_channel).CreateCheckoutAsync(
            request,
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<GetCheckoutResponse> GetCheckoutAsync(SecurityTokenDescriptor token, GetCheckoutRequest request) =>
        new CheckoutService.CheckoutServiceClient(_channel).GetCheckoutAsync(
            request,
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<ClearExpiredCheckoutUrlsResponse> ClearExpiredCheckoutUrlsAsync(SecurityTokenDescriptor token) =>
        new BillingMaintenanceService.BillingMaintenanceServiceClient(_channel).ClearExpiredCheckoutUrlsAsync(
            new Empty(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<DeliverBillingEventsResponse> DeliverBillingEventsAsync(SecurityTokenDescriptor token) =>
        new BillingMaintenanceService.BillingMaintenanceServiceClient(_channel).DeliverBillingEventsAsync(
            new Empty(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public Task<ProcessProviderEventsResponse> ProcessProviderEventsAsync(SecurityTokenDescriptor token) =>
        new BillingMaintenanceService.BillingMaintenanceServiceClient(_channel).ProcessProviderEventsAsync(
            new Empty(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    public string Issue(SecurityTokenDescriptor token)
    {
        token.SigningCredentials ??= new SigningCredentials(PrimaryKey, SecurityAlgorithms.EcdsaSha384);

        return new JsonWebTokenHandler().CreateToken(token);
    }

    private async Task InitializeAsync(
        Dictionary<string, string?> settings,
        Action<IServiceCollection>? configureServices
    )
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Development
        });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [PostgresConnectionSettings.ConnectionStringKey] = BillingFactory.UnavailableDatabase,
            ["Billing:Identity:Authority"] = BillingFactory.Issuer,
            ["Network:PublicPort"] = _ports.Public.ToString(),
            ["Network:GrpcPort"] = _ports.Grpc.ToString(),
            ["Kestrel:Endpoints:Health:Url"] = $"{Loopback}:{_ports.Public}",
            ["Kestrel:Endpoints:Grpc:Url"] = $"{Loopback}:{_ports.Grpc}",
            ["Kestrel:Endpoints:Grpc:Protocols"] = "Http2",
            ["Billing:PublicOrigin"] = $"{Loopback}:{_ports.Public}",
            ["Billing:Products:0:Id"] = TestProducts.Folio,
            ["Billing:Products:0:ClientId"] = TestProducts.FolioClient,
            ["Billing:Products:0:ReturnOrigins:0"] = TestProducts.FolioOrigin,
            ["Billing:Products:1:Id"] = TestProducts.Fit,
            ["Billing:Products:1:ClientId"] = TestProducts.FitClient,
            ["Billing:Products:1:ReturnOrigins:0"] = TestProducts.FitOrigin
        });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddBillingApi();
        builder.Services.AddSingleton<ILogEventSink>(Log);
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            options.Configuration = new OpenIdConnectConfiguration
            {
                Issuer = BillingFactory.Issuer,
                SigningKeys = { PrimaryKey, AlternateKey }
            }
        );
        configureServices?.Invoke(builder.Services);
        _app = builder.Build();
        _app.UseBillingApi();
        _app.MapBillingEndpoints();
        _app.MapGrpcService<UnprotectedProbe>().RequireRateLimiting(RateLimitPolicies.Grpc);
        MapHttpProbes(_app);
        _channel = GrpcChannel.ForAddress($"{Loopback}:{_ports.Grpc}");
        await _app.StartAsync(TestContext.Current.CancellationToken);
    }

    private static void MapHttpProbes(WebApplication app)
    {
        app.MapPost("/probe/body", async (HttpRequest request) =>
            {
                await request.Body.CopyToAsync(Stream.Null, request.HttpContext.RequestAborted);

                return Results.Ok();
            })
            .AllowAnonymous();
        app.MapGet("/probe/checkout", () => Results.Ok())
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Checkout);
        app.MapGet("/probe/webhook", (CancellationToken cancellationToken) =>
                Task.Delay(Timeout.Infinite, cancellationToken))
            .AllowAnonymous()
            .RequireRateLimiting(RateLimitPolicies.Webhook)
            .WithRequestTimeout(RequestTimeoutPolicies.Webhook);
        app.MapGet("/probe/slow", (CancellationToken cancellationToken) =>
                Task.Delay(Timeout.Infinite, cancellationToken))
            .AllowAnonymous();
        app.MapGet("/probe/failure", IResult () => throw new InvalidOperationException("private-failure-value"))
            .AllowAnonymous();
    }

    private Task<HttpResponseMessage> SendAsync(
        int port,
        HttpRequestMessage request,
        CancellationToken cancellationToken
    )
    {
        request.RequestUri = new Uri(new Uri($"{Loopback}:{port}"), request.RequestUri!.OriginalString);

        return _http.SendAsync(request, cancellationToken);
    }

    private Metadata Headers(SecurityTokenDescriptor token) =>
        new() { { "authorization", $"Bearer {Issue(token)}" } };

    private static (int Public, int Grpc) FreePorts()
    {
        using var first = new TcpListener(IPAddress.Loopback, 0);
        using var second = new TcpListener(IPAddress.Loopback, 0);
        first.Start();
        second.Start();

        return (((IPEndPoint)first.LocalEndpoint).Port, ((IPEndPoint)second.LocalEndpoint).Port);
    }
}
