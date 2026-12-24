using Billing.Integration.Tests.Support;
using Grpc.Core;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Integration.Tests.Api.Security;

public sealed class AuthorizationTests : IAsyncLifetime
{
    private static readonly DateTime LongExpired = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private ApiHost _host = null!;

    public async ValueTask InitializeAsync() =>
        _host = await ApiHost.StartAsync();

    public async ValueTask DisposeAsync() =>
        await _host.DisposeAsync();

    [Fact]
    public async Task Authorize_MissingEndpointPolicy_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.UnprotectedAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_TokenWithoutBillingRole_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff("identity.owner");

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReadAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_BillingViewerWriting_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff("billing.viewer");

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.WriteAsync(token));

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
        var token = TestTokens.Staff();
        token.Claims[claim] = value;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.WriteAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_DelegatedViewerReading_AllowsCall()
    {
        var token = TestTokens.Staff("billing.viewer");

        var response = await _host.ReadAsync(token);

        Assert.NotNull(response);
    }

    [Fact]
    public async Task Authorize_DelegatedAdminWriting_AllowsCall()
    {
        var token = TestTokens.Staff();

        var response = await _host.WriteAsync(token);

        Assert.NotNull(response);
    }

    [Fact]
    public async Task Authorize_IdentityMachineReadingReceipts_AllowsCall()
    {
        var token = TestTokens.Machine();

        var response = await _host.ReceiptsAsync(token);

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
        var token = TestTokens.Machine();
        token.Claims[claim] = value;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [InlineData("billing-admin")]
    [InlineData("billing-maintenance")]
    public async Task Authorize_ReceiptsTokenWithOtherAudience_ReturnsPermissionDenied(string audience)
    {
        var token = TestTokens.Machine();
        token.Audience = audience;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [InlineData("billing")]
    [InlineData("billing-maintenance")]
    public async Task Authorize_StaffTokenWithOtherAudienceReading_ReturnsPermissionDenied(string audience)
    {
        var token = TestTokens.Staff();
        token.Audience = audience;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReadAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [InlineData("billing")]
    [InlineData("billing-maintenance")]
    public async Task Authorize_StaffTokenWithOtherAudienceWriting_ReturnsPermissionDenied(string audience)
    {
        var token = TestTokens.Staff();
        token.Audience = audience;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.WriteAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_WorkerCallingMaintenance_AllowsCall()
    {
        var token = TestTokens.Maintenance();

        var response = await _host.MaintenanceAsync(token);

        Assert.NotNull(response);
    }

    [Theory]
    [InlineData("billing")]
    [InlineData("billing-admin")]
    public async Task Authorize_WorkerTokenWithOtherAudience_ReturnsPermissionDenied(string audience)
    {
        var token = TestTokens.Maintenance();
        token.Audience = audience;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.MaintenanceAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_ReceiptsTokenCallingMaintenance_ReturnsPermissionDenied()
    {
        var token = TestTokens.Machine();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.MaintenanceAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_StaffTokenCallingMaintenance_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.MaintenanceAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_MaintenanceTokenReadingReceipts_ReturnsPermissionDenied()
    {
        var token = TestTokens.Maintenance();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task DeliverBillingEvents_WorkerToken_ReturnsUnimplemented()
    {
        var token = TestTokens.Maintenance();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.DeliverBillingEventsAsync(token));

        Assert.Equal(StatusCode.Unimplemented, error.StatusCode);
    }

    [Fact]
    public async Task ProcessProviderEvents_WorkerToken_ReturnsUnimplemented()
    {
        var token = TestTokens.Maintenance();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ProcessProviderEventsAsync(token));

        Assert.Equal(StatusCode.Unimplemented, error.StatusCode);
    }

    [Fact]
    public async Task DeliverBillingEvents_ReceiptsToken_ReturnsPermissionDenied()
    {
        var token = TestTokens.Machine();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.DeliverBillingEventsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task ProcessProviderEvents_StaffToken_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff();

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ProcessProviderEventsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_MachineTokenWithOtherAlgorithm_ReturnsUnauthenticated()
    {
        var token = TestTokens.Machine();
        token.SigningCredentials = _host.AlternateCredentials;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_StaffTokenWithOtherAlgorithm_ReturnsUnauthenticated()
    {
        var token = TestTokens.Staff();
        token.SigningCredentials = _host.AlternateCredentials;

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.WriteAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    public async Task Authorize_MissingOrUnpublishedKeyId_ReturnsUnauthenticated(string? keyId)
    {
        var token = TestTokens.Machine();
        var key = _host.PrimaryKey;
        key.KeyId = keyId;
        token.SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.EcdsaSha384);

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_WrongIssuer_ReturnsUnauthenticated()
    {
        var token = TestTokens.Staff();
        token.Issuer = "https://other.example.test/";

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReadAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_WrongAudience_ReturnsUnauthenticated()
    {
        var token = TestTokens.Machine();
        token.Audience = "folio-admin";

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReceiptsAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }

    [Fact]
    public async Task Authorize_ExpiredToken_ReturnsUnauthenticated()
    {
        var token = TestTokens.Staff();
        token.IssuedAt = LongExpired;
        token.NotBefore = LongExpired;
        token.Expires = LongExpired.AddMinutes(1);

        var error = await Assert.ThrowsAsync<RpcException>(() => _host.ReadAsync(token));

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }
}
