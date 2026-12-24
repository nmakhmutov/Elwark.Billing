using Billing.Integration.Tests.Support;
using Serilog.Events;

namespace Billing.Integration.Tests.Api.Hosting;

public sealed class RequestLoggingTests
{
    private const string PrivateValue = "private-user@example.test";

    private static readonly string[] CompletionFields =
        ["ApplicationName", "Environment", "TraceId", "RequestMethod", "StatusCode", "ElapsedMilliseconds"];

    [Fact]
    public async Task Get_UnmappedPathAndQuery_LogsOneSafeCompletion()
    {
        await using var host = await ApiHost.StartAsync();

        using var response = await host.GetPublicAsync($"/{PrivateValue}?token={PrivateValue}");

        var completion = await host.Log.Completion.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(LogEventLevel.Information, completion.Level);
        Assert.All(CompletionFields, field => Assert.Contains(field, completion.Properties.Keys));
        Assert.DoesNotContain(
            host.Log.Events,
            entry => entry.RenderMessage().Contains(PrivateValue, StringComparison.Ordinal)
                || entry.Properties.Values.Any(
                    value => value.ToString().Contains(PrivateValue, StringComparison.Ordinal)
                )
        );
    }

    [Fact]
    public async Task ListReceipts_Success_LogsGrpcMethodAndStatus()
    {
        await using var host = await ApiHost.StartAsync();

        await host.ReceiptsAsync(TestTokens.Machine());

        var completion = await host.Log.Completion.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(
            "\"/elwark.billing.v1.ReceiptsService/ListReceipts\"",
            completion.Properties["GrpcMethod"].ToString()
        );
        Assert.Equal("\"OK\"", completion.Properties["GrpcStatus"].ToString());
    }

    [Fact]
    public async Task Get_SuccessfulProbe_LogsAtDebug()
    {
        await using var host = await ApiHost.StartAsync(new Dictionary<string, string?>
        {
            ["Serilog:MinimumLevel:Default"] = "Debug"
        });

        using var response = await host.GetPublicAsync("/healthz");

        var completion = await host.Log.Completion.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(LogEventLevel.Debug, completion.Level);
    }
}
