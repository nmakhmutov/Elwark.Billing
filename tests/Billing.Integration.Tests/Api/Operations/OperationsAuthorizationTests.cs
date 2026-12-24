using Billing.Integration.Tests.Support;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Operations;

public sealed class OperationsAuthorizationTests : IAsyncLifetime
{
    private const string Admin = "billing.admin";
    private const string Viewer = "billing.viewer";
    private const string OtherRole = "identity.owner";
    private const string ReadScope = "billing.admin.read";
    private ApiHost _host = null!;

    public static TheoryData<string> Reads =>
        [
            "ListOffers", "ListPrices", "ListProviders", "ListOrders", "GetOrder", "ListPaymentEvents",
            "ListReviewEvents"
        ];

    public static TheoryData<string> Writes =>
        [
            "SetOffer", "DeleteOffer", "SetPrice", "DeletePrice", "SetProvider", "RefundOrder", "RetryReviewEvent"
        ];

    public static TheoryData<string> Operations => [.. Reads, .. Writes];

    public async ValueTask InitializeAsync() =>
        _host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Billing:Providers:Fake:Enabled"] = bool.TrueString
        });

    public async ValueTask DisposeAsync() =>
        await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Authorize_AdminCallingAnyOperation_ReachesStorage(string operation)
    {
        var token = TestTokens.Staff(Admin);

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Authorize_ViewerReading_ReachesStorage(string operation)
    {
        var token = TestTokens.Staff(Viewer);

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.Unavailable, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Authorize_ViewerWriting_ReturnsPermissionDenied(string operation)
    {
        var token = TestTokens.Staff(Viewer);

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Authorize_StaffTokenWithoutBillingRole_ReturnsPermissionDenied(string operation)
    {
        var token = TestTokens.Staff(OtherRole);

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Authorize_StaffTokenWithoutRoleClaim_ReturnsPermissionDenied(string operation)
    {
        var token = TestTokens.Staff();
        token.Claims.Remove("role");
        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Writes))]
    public async Task Authorize_ReadScopeTokenWriting_ReturnsPermissionDenied(string operation)
    {
        var token = TestTokens.Staff(Admin);
        token.Claims["scope"] = ReadScope;

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Authorize_MachineToken_ReturnsPermissionDenied(string operation)
    {
        var token = TestTokens.Machine();

        var calls = new OperationCalls(_host);

        var error = await Assert.ThrowsAsync<RpcException>(() => calls.InvokeAsync(operation, token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task Authorize_NoToken_ReturnsUnauthenticated(string operation)
    {
        var call = () => new OperationCalls(_host).InvokeAsync(operation);

        var error = await Assert.ThrowsAsync<RpcException>(call);

        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
    }
}
