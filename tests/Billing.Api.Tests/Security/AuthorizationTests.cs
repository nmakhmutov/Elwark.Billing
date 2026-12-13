using Grpc.Core;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Api.Tests.Security;

public sealed class AuthorizationTests(GrpcHost host) : IClassFixture<GrpcHost>
{
    [Fact]
    public async Task Authorize_MissingEndpointPolicy_ReturnsPermissionDenied()
    {
        var token = StaffToken();

        var error = await Assert.ThrowsAsync<RpcException>(() => host.UnprotectedAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_TokenWithoutBillingRole_ReturnsPermissionDenied()
    {
        var token = StaffToken("identity.owner");

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_BillingViewerWriting_ReturnsPermissionDenied()
    {
        var token = StaffToken("billing.viewer");

        var error = await Assert.ThrowsAsync<RpcException>(() => host.WriteAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [InlineData("client_id", "elwark.folio.api")]
    [InlineData("act", "invalid")]
    [InlineData("acr", "password")]
    [InlineData("sid", "invalid")]
    [InlineData("sub", "0")]
    [InlineData("scope", "billing.admin.read")]
    [InlineData("gty", "client_credentials")]
    public async Task Authorize_InvalidDelegation_ReturnsPermissionDenied(string claim, string value)
    {
        var token = StaffToken();
        token.Claims[claim] = value;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.WriteAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_DelegatedViewerReading_AllowsCall()
    {
        var token = StaffToken("billing.viewer");

        var response = await host.ReadAsync(token);

        Assert.NotNull(response);
    }

    [Fact]
    public async Task Authorize_DelegatedAdminWriting_AllowsCall()
    {
        var token = StaffToken();

        var response = await host.WriteAsync(token);

        Assert.NotNull(response);
    }

    [Fact]
    public async Task Authorize_IdentityMachineReadingReceipts_AllowsCall()
    {
        var token = MachineToken();

        var response = await host.ReceiptsAsync(token);

        Assert.NotNull(response);
    }

    [Theory]
    [InlineData("client_id", "elwark.fit.api")]
    [InlineData("sub", "elwark.fit.api")]
    [InlineData("azp", "elwark.folio.api")]
    [InlineData("scope", "other.billing.receipts.read")]
    [InlineData("gty", "authorization_code")]
    public async Task Authorize_InvalidMachineCredentials_ReturnsPermissionDenied(string claim, string value)
    {
        var token = MachineToken();
        token.Claims[claim] = value;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_MachineTokenWithOtherAlgorithm_ReturnsUnauthenticated()
    {
        var token = MachineToken();
        token.SigningCredentials = host.AlternateCredentials;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_StaffTokenWithOtherAlgorithm_ReturnsUnauthenticated()
    {
        var token = StaffToken();
        token.SigningCredentials = host.AlternateCredentials;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.WriteAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public async Task Authorize_MissingOrUnpublishedKeyId_ReturnsUnauthenticated(string? keyId)
    {
        var token = MachineToken();
        var key = host.PrimaryKey;
        key.KeyId = keyId;
        token.SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha384);

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_WrongIssuer_ReturnsUnauthenticated()
    {
        var token = StaffToken();
        token.Issuer = "https://other.example.test/";

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_WrongAudience_ReturnsUnauthenticated()
    {
        var token = MachineToken();
        token.Audience = "folio-admin";

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_ExpiredToken_ReturnsUnauthenticated()
    {
        var token = StaffToken();
        var now = TimeProvider.System.GetUtcNow().UtcDateTime;
        token.NotBefore = now.AddMinutes(-2);
        token.Expires = now.AddMinutes(-1);

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ReadAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    private static SecurityTokenDescriptor StaffToken(string role = "billing.admin") =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing-admin",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.backoffice.web",
                ["act"] = new Dictionary<string, object> { ["sub"] = "elwark.backoffice.web" },
                ["acr"] = "elwark:passkey-uv",
                ["sub"] = "1234",
                ["sid"] = Guid.CreateVersion7().ToString("D"),
                ["scope"] = "billing.admin.read billing.admin.write",
                ["role"] = role
            }
        };

    private static SecurityTokenDescriptor MachineToken() =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.identity.api",
                ["sub"] = "elwark.identity.api",
                ["gty"] = "client_credentials",
                ["scope"] = "billing.receipts.read"
            }
        };
}
