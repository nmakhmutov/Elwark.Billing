using System.Net;
using System.Net.Http.Headers;
using Billing.Infrastructure.Persistence;
using Billing.Integration.Tests.Support;
using Grpc.Core;

namespace Billing.Integration.Tests.Api.Maintenance;

public sealed class ClearExpiredCheckoutUrlsTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    private const string Method =
        "/elwark.billing.maintenance.v1.BillingMaintenanceService/ClearExpiredCheckoutUrls";

    [Fact]
    public async Task ClearExpiredCheckoutUrls_WorkerToken_ClearsOnlyExpiredUrls()
    {
        await Postgres.SeedCheckoutsAsync("expired", 2, CheckoutSeeding.Expired);
        await Postgres.SeedCheckoutsAsync("live", 1, CheckoutSeeding.Live);
        await using var host = await StartAsync();

        var response = await host.ClearExpiredCheckoutUrlsAsync(TestTokens.Maintenance());

        Assert.Equal(2, response.ClearedCount);
        Assert.Equal(
            [("expired-0", null), ("expired-1", null), ("live-0", CheckoutSeeding.Url)],
            (await Postgres.CheckoutsAsync())
                .Select(checkout => (checkout.IdempotencyKey?.Value, checkout.Url?.Value))
        );
    }

    [Theory]
    [InlineData("billing")]
    [InlineData("billing-admin")]
    public async Task ClearExpiredCheckoutUrls_ForeignAudience_IsDeniedAndKeepsTheUrl(string audience)
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await using var host = await StartAsync();
        var token = TestTokens.Maintenance();
        token.Audience = audience;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ClearExpiredCheckoutUrlsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal(CheckoutSeeding.Url, Assert.Single(await Postgres.CheckoutsAsync()).Url?.Value);
    }

    [Theory]
    [InlineData("client_id", "elwark.fit.worker")]
    [InlineData("sub", "elwark.fit.worker")]
    [InlineData("scope", "billing.receipts.read")]
    [InlineData("gty", "authorization_code")]
    public async Task ClearExpiredCheckoutUrls_ForeignClaim_IsDeniedAndKeepsTheUrl(string claim, string value)
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await using var host = await StartAsync();
        var token = TestTokens.Maintenance();
        token.Claims[claim] = value;

        var error = await Assert.ThrowsAsync<RpcException>(() => host.ClearExpiredCheckoutUrlsAsync(token));

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
        Assert.Equal(CheckoutSeeding.Url, Assert.Single(await Postgres.CheckoutsAsync()).Url?.Value);
    }

    [Fact]
    public async Task ClearExpiredCheckoutUrls_StaffToken_IsDenied()
    {
        await using var host = await StartAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            host.ClearExpiredCheckoutUrlsAsync(TestTokens.Staff())
        );

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task ClearExpiredCheckoutUrls_ReceiptsToken_IsDenied()
    {
        await using var host = await StartAsync();

        var error = await Assert.ThrowsAsync<RpcException>(() =>
            host.ClearExpiredCheckoutUrlsAsync(TestTokens.Machine())
        );

        Assert.Equal(StatusCode.PermissionDenied, error.StatusCode);
    }

    [Fact]
    public async Task ClearExpiredCheckoutUrls_PublicPortWithWorkerToken_ReturnsNotFound()
    {
        await Postgres.SeedCheckoutsAsync("expired", 1, CheckoutSeeding.Expired);
        await using var host = await StartAsync();
        var content = new ByteArrayContent(new byte[5]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        var request = new HttpRequestMessage(HttpMethod.Post, Method) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Issue(TestTokens.Maintenance()));

        using var response = await host.SendPublicAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(CheckoutSeeding.Url, Assert.Single(await Postgres.CheckoutsAsync()).Url?.Value);
    }

    private Task<ApiHost> StartAsync() =>
        ApiHost.StartAsync(new Dictionary<string, string?>
        {
            [PostgresConnectionSettings.ConnectionStringKey] = Postgres.ConnectionString
        });
}
