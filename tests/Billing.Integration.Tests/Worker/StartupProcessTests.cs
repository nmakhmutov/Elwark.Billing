extern alias worker;

using System.Diagnostics;
using System.Text.Json;

namespace Billing.Integration.Tests.Worker;

public sealed class StartupProcessTests
{
    private const string PrivateValue = "private-startup-value";
    private const string FatalMessage = "Worker startup failed";
    private const string ApplicationName = "Billing.Worker";
    private const string JsonFatalLevel = "\"@l\":\"Fatal\"";
    private const string SecureEndpoint = "https://api.example.test:8081";

    [Fact]
    public async Task Main_InvalidKestrelHealthUrlInProduction_WritesOneSafeJsonFatalAndExitsNonzero()
    {
        var run = await RunAsync("Production", SecureEndpoint, PrivateValue);

        var line = Assert.Single(
            run.Lines,
            candidate => candidate.Contains(JsonFatalLevel, StringComparison.Ordinal)
        );
        using var json = JsonDocument.Parse(line);
        Assert.StartsWith(FatalMessage, json.RootElement.GetProperty("@m").GetString(), StringComparison.Ordinal);
        Assert.Equal(ApplicationName, json.RootElement.GetProperty("ApplicationName").GetString());
        Assert.Equal("Production", json.RootElement.GetProperty("Environment").GetString());
        Assert.DoesNotContain(PrivateValue, run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateValue, run.Error, StringComparison.Ordinal);
        Assert.NotEqual(0, run.ExitCode);
    }

    [Fact]
    public async Task Main_InvalidKestrelHealthUrlInDevelopment_WritesReadableFatal()
    {
        var run = await RunAsync("Development", SecureEndpoint, PrivateValue);

        var line = Assert.Single(
            run.Lines,
            candidate => candidate.Contains(FatalMessage, StringComparison.Ordinal)
        );
        Assert.StartsWith("[", line, StringComparison.Ordinal);
        Assert.Contains(ApplicationName, line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Main_InvalidMaintenanceEndpoint_NamesTheSettingWithoutTheValue()
    {
        var run = await RunAsync("Production", $"ftp://{PrivateValue}", "http://127.0.0.1:0");

        var line = Assert.Single(
            run.Lines,
            candidate => candidate.Contains(JsonFatalLevel, StringComparison.Ordinal)
        );
        Assert.Contains("Maintenance:Endpoint", line, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateValue, run.Output, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateValue, run.Error, StringComparison.Ordinal);
    }

    private static async Task<ProcessRun> RunAsync(string environment, string maintenance, string healthUrl)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var process = Process.Start(new ProcessStartInfo(
            "dotnet",
            [
                typeof(worker::Program).Assembly.Location,
                $"--environment={environment}",
                $"--Maintenance:Endpoint={maintenance}",
                "--MachineTokens:Endpoint=https://identity.example.test/connect/token",
                $"--MachineTokens:ClientSecret={PrivateValue}",
                $"--Kestrel:Endpoints:Health:Url={healthUrl}"
            ]
        )
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        })!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            await Task.WhenAll(output, error, process.WaitForExitAsync(cancellationToken));

            return new ProcessRun(process.ExitCode, await output, await error);
        }
        finally
        {
            process.Kill(entireProcessTree: true);
        }
    }

    private sealed record ProcessRun(int ExitCode, string Output, string Error)
    {
        public string[] Lines => Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);
    }
}
