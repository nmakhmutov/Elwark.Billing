using System.Diagnostics;
using System.Text.Json;

namespace Billing.Integration.Tests.Api;

public sealed class StartupProcessTests
{
    private const string PrivateValue = "private-startup-value";
    private const string FatalMessage = "API startup failed";

    [Fact]
    public async Task Main_InvalidPublicPort_WritesOneSafeFatalAndExitsNonzero()
    {
        var run = await RunAsync("--environment=Production", $"--Network:PublicPort={PrivateValue}");

        var line = Assert.Single(run.Lines);
        using var json = JsonDocument.Parse(line);
        Assert.Equal("Fatal", json.RootElement.GetProperty("@l").GetString());
        Assert.DoesNotContain(PrivateValue, line, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateValue, run.Error, StringComparison.Ordinal);
        Assert.NotEqual(0, run.ExitCode);
    }

    [Fact]
    public async Task Main_InvalidIdentityAuthority_NamesTheKeyWithoutTheValue()
    {
        var run = await RunAsync(
            "--environment=Development",
            "--ConnectionStrings:PostgreSQL=Host=127.0.0.1;Port=1;Database=billing",
            $"--Billing:Identity:Authority=https://user:{PrivateValue}@identity.example.test/"
        );

        var line = Assert.Single(run.Lines);
        Assert.Contains(FatalMessage, line, StringComparison.Ordinal);
        Assert.Contains("Billing:Identity:Authority", line, StringComparison.Ordinal);
        Assert.DoesNotContain(PrivateValue, line, StringComparison.Ordinal);
    }

    private static async Task<ProcessRun> RunAsync(params string[] arguments)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var process = Process.Start(
            new ProcessStartInfo("dotnet", [typeof(Program).Assembly.Location, .. arguments])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false
            }
        )!;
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
