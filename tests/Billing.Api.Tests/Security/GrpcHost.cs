using System.Security.Cryptography;
using Billing.Api.Hosting;
using Billing.Infrastructure;
using Elwark.Contracts.Billing.Admin.V1;
using Elwark.Contracts.Billing.V1;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Api.Tests.Security;

public sealed class GrpcHost : IAsyncLifetime
{
    private readonly ECDsa _primary = ECDsa.Create(ECCurve.NamedCurves.nistP384);
    private readonly ECDsa _alternate = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    private WebApplication _app = null!;
    private GrpcChannel _channel = null!;

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration[BillingConfiguration.ConnectionStringKey] = BillingFactory.UnavailableDatabase;
        builder.Configuration["Billing:Identity:Authority"] = BillingFactory.Issuer;
        builder.AddBillingApi();
        builder.Services.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
            options.Configuration = new OpenIdConnectConfiguration
            {
                Issuer = BillingFactory.Issuer,
                SigningKeys = { PrimaryKey, AlternateKey }
            }
        );
        _app = builder.Build().MapBillingApi();
        _app.MapGrpcService<OperationsProbe>();
        _app.MapGrpcService<ReceiptsProbe>();
        await _app.StartAsync(TestContext.Current.CancellationToken);
        _channel = GrpcChannel.ForAddress("https://billing.test", new GrpcChannelOptions
        {
            HttpHandler = _app.GetTestServer().CreateHandler()
        });
    }

    public async ValueTask DisposeAsync()
    {
        _channel.Dispose();
        await _app.DisposeAsync();
        _primary.Dispose();
        _alternate.Dispose();
    }

    internal Task<GetOrderResponse> UnprotectedAsync(SecurityTokenDescriptor token) =>
        new OperationsService.OperationsServiceClient(_channel).GetOrderAsync(
            new GetOrderRequest(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    internal Task<ListOrdersResponse> ReadAsync(SecurityTokenDescriptor token) =>
        new OperationsService.OperationsServiceClient(_channel).ListOrdersAsync(
            new ListOrdersRequest(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    internal Task<Empty> WriteAsync(SecurityTokenDescriptor token) =>
        new OperationsService.OperationsServiceClient(_channel).RefundOrderAsync(
            new RefundOrderRequest(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    internal Task<ListReceiptsResponse> ReceiptsAsync(SecurityTokenDescriptor token) =>
        new ReceiptsService.ReceiptsServiceClient(_channel).ListReceiptsAsync(
            new ListReceiptsRequest(),
            Headers(token),
            cancellationToken: TestContext.Current.CancellationToken
        ).ResponseAsync;

    internal ECDsaSecurityKey PrimaryKey => new(_primary) { KeyId = "current" };

    private ECDsaSecurityKey AlternateKey => new(_alternate) { KeyId = "alternate" };

    internal SigningCredentials AlternateCredentials =>
        new(AlternateKey, SecurityAlgorithms.EcdsaSha256);

    private Metadata Headers(SecurityTokenDescriptor token)
    {
        token.SigningCredentials ??= new SigningCredentials(PrimaryKey, SecurityAlgorithms.EcdsaSha384);
        var value = new JsonWebTokenHandler().CreateToken(token);

        return new Metadata { { "authorization", $"Bearer {value}" } };
    }
}
