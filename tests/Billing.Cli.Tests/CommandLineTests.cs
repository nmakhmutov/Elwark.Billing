using Microsoft.Extensions.Hosting;
using CliProgram = Billing.Cli.Program;

namespace Billing.Cli.Tests;

public sealed class CommandLineTests
{
    private const string FakeEnabledKey = "Billing:Providers:Fake:Enabled";

    [Theory]
    [InlineData()]
    [InlineData("unknown")]
    [InlineData("migrate", "extra")]
    public async Task Main_InvalidCommand_ReturnsUsageError(params string[] args)
    {
        var exitCode = await CliProgram.Main(args);

        Assert.Equal(2, exitCode);
    }

    [Theory]
    [InlineData("Development", null, true)]
    [InlineData("Staging", null, false)]
    [InlineData("Staging", "false", false)]
    [InlineData("Staging", "true", true)]
    [InlineData("Production", "true", false)]
    [InlineData("Ci", "true", false)]
    public void ShouldSeedFakeCatalog_ConfiguredEnvironment_ReturnsWhetherSeedingIsAllowed(
        string environment,
        string? enabled,
        bool expected
    )
    {
        var builder = Host.CreateEmptyApplicationBuilder(new HostApplicationBuilderSettings
        {
            EnvironmentName = environment
        });
        builder.Configuration[FakeEnabledKey] = enabled;

        var seed = CliProgram.ShouldSeedFakeCatalog(builder);

        Assert.Equal(expected, seed);
    }

    [Fact]
    public void Assembly_DatabaseCli_UsesInnerTypesWithoutDeclaringGuidIdsOrReferencingOtherHosts()
    {
        var cli = typeof(CliProgram).Assembly;

        Assert.Contains(cli.GetReferencedAssemblies(), reference => reference.Name == "Billing.Infrastructure");
        Assert.DoesNotContain(
            cli.GetReferencedAssemblies(),
            reference => reference.Name is "Billing.Api" or "Billing.Worker"
        );
        Assert.DoesNotContain(cli.GetTypes(), type => type.Name.EndsWith("Id", StringComparison.Ordinal));
    }
}
