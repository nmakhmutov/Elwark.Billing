using Billing.Integration.Tests.Support;
using Elwark.Contracts.Billing.V1;
using Elwark.Contracts.Common.V1;
using Grpc.Core;
using Serilog.Events;

namespace Billing.Integration.Tests.Api.Hosting;

public sealed class RequestLoggingTests
{
    private const string PrivateValue = "private-user@example.test";

    [Fact]
    public async Task Get_UnmappedPathAndQuery_EmitsNoCompletionOrSecret()
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetPublicAsync($"/{PrivateValue}?token={PrivateValue}");

        await host.StopAsync();
        Assert.DoesNotContain(host.Log.Events, entry => entry.Properties.ContainsKey("RequestMethod")
            && entry.Properties.ContainsKey("StatusCode"));
        Assert.DoesNotContain(
            host.Log.Events,
            entry => entry.RenderMessage().Contains(PrivateValue, StringComparison.Ordinal)
                || entry.Properties.Values.Any(
                    value => value.ToString().Contains(PrivateValue, StringComparison.Ordinal)
                )
        );
    }

    [Fact]
    public async Task Get_UnexpectedFailure_LogsTheTypeWithoutExceptionText()
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetPublicAsync("/probe/failure");

        var failure = Assert.Single(host.Log.Events, entry => entry.Properties.ContainsKey("ExceptionType"));
        Assert.Equal("\"InvalidOperationException\"", failure.Properties["ExceptionType"].ToString());
        Assert.DoesNotContain(
            host.Log.Events,
            entry => Describe(entry).Contains("private-failure-value", StringComparison.Ordinal)
        );
    }

    [Fact]
    public async Task ListOffers_DatabaseUnavailable_LogsTheTypeWithoutSqlOrAddress()
    {
        await using var host = await ApiHost.StartAsync();
        var request = new ListOffersRequest { ProductId = new ProductId { Value = TestProducts.Folio } };

        await Assert.ThrowsAsync<RpcException>(() => host.ListOffersAsync(TestTokens.Product(), request));

        Assert.Single(host.Log.Events, entry => entry.Properties.ContainsKey("ExceptionType"));
        Assert.DoesNotContain(
            host.Log.Events,
            entry => Describe(entry).Contains("SELECT ", StringComparison.Ordinal)
                || Describe(entry).Contains("127.0.0.1", StringComparison.Ordinal)
                || entry.Exception is not null
        );
    }

    private static string Describe(LogEvent entry) =>
        $"{entry.RenderMessage()} {string.Join(' ', entry.Properties.Values)}";
}
