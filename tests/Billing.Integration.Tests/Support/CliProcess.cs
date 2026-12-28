using System.Diagnostics;
using System.Reflection;

namespace Billing.Integration.Tests.Support;

internal sealed record CliProcess(int ExitCode, string Error)
{
    internal static async Task<CliProcess> RunAsync(
        string command,
        string connectionString,
        string? role = null,
        string environment = "Ci"
    )
    {
        var outputDirectory = typeof(CliProcess).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Single(attribute => attribute.Key == "BillingCliOutput").Value!;
        var start = new ProcessStartInfo("dotnet", ["Billing.Cli.dll", command])
        {
            WorkingDirectory = outputDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.Environment["DOTNET_ENVIRONMENT"] = environment;
        start.Environment["ConnectionStrings__PostgreSQL"] = connectionString;
        start.Environment["Persistence__RootCertificatePem"] = "";
        start.Environment["Persistence__RuntimeRole"] = role ?? "";
        using var bound = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        bound.CancelAfter(TimeSpan.FromMinutes(2));
        using var process = Process.Start(start)!;
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(bound.Token);
            var error = process.StandardError.ReadToEndAsync(bound.Token);
            await Task.WhenAll(output, error, process.WaitForExitAsync(bound.Token));

            return new CliProcess(process.ExitCode, await error);
        }
        finally
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
    }
}
