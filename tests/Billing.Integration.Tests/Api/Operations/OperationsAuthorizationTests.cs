using Billing.Domain.Extensions;
using Billing.Integration.Tests.Support;
using Grpc.Core;
using Microsoft.IdentityModel.Tokens;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class OperationsAuthorizationTests : IAsyncLifetime
{
    private const string Admin = "billing.admin";
    private const string Viewer = "billing.viewer";
    private const string OtherRole = "identity.owner";
    private const string ReadScope = "billing.admin.read";
    private ApiHost _host = null!;

    private static readonly string[] Reads =
        [
            "ListOffers", "ListPrices", "ListProviders", "ListOrders", "GetOrder", "ListPaymentEvents",
            "ListReviewEvents", "ListRefundReviews"
        ];

    private static readonly string[] Writes =
        [
            "SetOffer", "DeleteOffer", "SetPrice", "DeletePrice", "SetProvider", "RefundOrder", "RetryReviewEvent",
            "RequestRefundCheck", "ConfirmRefundResult"
        ];

    private static readonly string[] Operations = [.. Reads, .. Writes];

    public async ValueTask InitializeAsync() =>
        _host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Billing:Providers:Fake:Enabled"] = bool.TrueString
        });

    public async ValueTask DisposeAsync() =>
        await _host.DisposeAsync();

    [Fact]
    public async Task Authorize_AdminCallingAnyOperation_ReachesStorage() =>
        await AssertOperationsAsync(Operations, TestTokens.Staff(Admin), StatusCode.Unavailable);

    [Fact]
    public async Task Authorize_ViewerReading_ReachesStorage() =>
        await AssertOperationsAsync(Reads, TestTokens.Staff(Viewer), StatusCode.Unavailable);

    [Fact]
    public async Task Authorize_ViewerReadingWithoutVerificationTime_ReachesStorage()
    {
        var token = TestTokens.Staff(Viewer);
        token.Claims.Remove("elwark:user_verified_at");

        await AssertOperationsAsync(Reads, token, StatusCode.Unavailable);
    }

    [Fact]
    public async Task Authorize_AdminWithAdditionalRole_CanReadAndWrite()
    {
        var token = TestTokens.Staff(Admin);
        token.Claims["role"] = new[] { OtherRole, Admin };

        await AssertOperationsAsync(Operations, token, StatusCode.Unavailable);
    }

    [Theory]
    [InlineData(-121)]
    [InlineData(30)]
    public async Task Authorize_WriteWithStaleOrFutureVerification_ReturnsPermissionDenied(int offset)
    {
        var token = TestTokens.Staff(Admin, TimeProvider.System.UtcNow.AddSeconds(offset));

        await AssertOperationsAsync(Writes, token, StatusCode.PermissionDenied);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("invalid")]
    [InlineData("999999999999")]
    public async Task Authorize_WriteWithMissingOrInvalidVerification_ReturnsPermissionDenied(string? verified)
    {
        const string claim = "elwark:user_verified_at";
        var token = TestTokens.Staff(Admin);
        if (verified is null)
            token.Claims.Remove(claim);
        else
            token.Claims[claim] = verified;

        await AssertOperationsAsync(Writes, token, StatusCode.PermissionDenied);
    }

    [Fact]
    public async Task Authorize_ViewerWriting_ReturnsPermissionDenied() =>
        await AssertOperationsAsync(Writes, TestTokens.Staff(Viewer), StatusCode.PermissionDenied);

    [Fact]
    public async Task Authorize_StaffTokenWithoutBillingRole_ReturnsPermissionDenied() =>
        await AssertOperationsAsync(Operations, TestTokens.Staff(OtherRole), StatusCode.PermissionDenied);

    [Fact]
    public async Task Authorize_StaffTokenWithoutRoleClaim_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff();
        token.Claims.Remove("role");

        await AssertOperationsAsync(Operations, token, StatusCode.PermissionDenied);
    }

    [Fact]
    public async Task Authorize_ReadScopeTokenWriting_ReturnsPermissionDenied()
    {
        var token = TestTokens.Staff(Admin);
        token.Claims["scope"] = ReadScope;

        await AssertOperationsAsync(Writes, token, StatusCode.PermissionDenied);
    }

    [Fact]
    public async Task Authorize_MachineToken_ReturnsPermissionDenied() =>
        await AssertOperationsAsync(Operations, TestTokens.Machine(), StatusCode.PermissionDenied);

    [Fact]
    public async Task Authorize_NoToken_ReturnsUnauthenticated() =>
        await AssertOperationsAsync(Operations, null, StatusCode.Unauthenticated);

    private async Task AssertOperationsAsync(
        IEnumerable<string> operations,
        SecurityTokenDescriptor? token,
        StatusCode expected
    )
    {
        var calls = new OperationCalls(_host);

        await Assert.AllAsync(operations, async operation =>
        {
            var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

            Assert.Equal(expected, error.StatusCode);
        });
    }
}
