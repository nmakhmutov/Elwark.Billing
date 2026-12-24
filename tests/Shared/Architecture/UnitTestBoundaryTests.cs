namespace Billing.Tests.Architecture;

public sealed class UnitTestBoundaryTests
{
    [Fact]
    public void References_UnitTestAssembly_ExcludeIntegrationDependencies()
    {
        var references = typeof(UnitTestBoundaryTests).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is { } name
            && (name.StartsWith("Testcontainers", StringComparison.Ordinal)
                || name == "DotNet.Testcontainers"
                || name == "Microsoft.AspNetCore.Mvc.Testing"
                || name == "Microsoft.AspNetCore.TestHost"
                || name.EndsWith(".Integration.Tests", StringComparison.Ordinal)));
    }
}
