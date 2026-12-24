using System.Net;
using System.Net.Http.Headers;
using Billing.Integration.Tests.Support;

namespace Billing.Integration.Tests.Api.Hosting;

public sealed class PortsTests
{
    private const string ReceiptsMethod = "/elwark.billing.v1.ReceiptsService/ListReceipts";
    private const string ReceiptMethod = "/elwark.billing.v1.ReceiptsService/GetReceipt";

    [Fact]
    public async Task GetHealthz_PublicPort_ReturnsHealthy()
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetPublicAsync("/healthz");

        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("/healthz")]
    [InlineData("/readyz")]
    [InlineData("/probe/checkout")]
    public async Task Get_HttpPathOnInternalPort_ReturnsNotFound(string path)
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetInternalAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData(ReceiptsMethod)]
    [InlineData(ReceiptMethod)]
    public async Task PostGrpc_PublicPort_ReturnsNotFound(string method)
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.SendPublicAsync(GrpcRequest(method));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostGrpc_UnknownServiceOnInternalPort_ReturnsNotFound()
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.SendInternalAsync(GrpcRequest("/unknown.Service/Method"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task GetHealthz_ForeignHostOnPublicPort_ReturnsBadRequest()
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Network:PublicHost"] = "billing.example.test"
        });

        using var response = await host.GetPublicAsync("/healthz");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostGrpc_ForeignHostOnInternalPort_ReturnsBadRequest()
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Network:GrpcAllowedHosts"] = "billing-api"
        });

        using var response = await host.SendInternalAsync(GrpcRequest(ReceiptsMethod));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static HttpRequestMessage GrpcRequest(string path)
    {
        var content = new ByteArrayContent(new byte[5]);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");

        return new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
    }
}
