using Billing.Application;
using Billing.Infrastructure.Persistence;

namespace Billing.Infrastructure.Tests;

public sealed class LayerBoundaryTests
{
    [Fact]
    public void References_Infrastructure_ExcludeHosts()
    {
        var references = typeof(BillingDbContext).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is "Billing.Api" or "Billing.Worker");
    }

    [Fact]
    public void References_Application_ExcludePersistence()
    {
        var references = typeof(IUnitOfWork).Assembly.GetReferencedAssemblies();

        Assert.DoesNotContain(references, reference => reference.Name is { } name
            && (name == "Billing.Infrastructure"
                || name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
                || name.StartsWith("Npgsql", StringComparison.Ordinal)));
    }

    [Fact]
    public void UnitOfWork_Infrastructure_HasOneSealedImplementation()
    {
        var types = typeof(BillingDbContext).Assembly.GetTypes();

        var implementations = types
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.IsAssignableTo(typeof(IUnitOfWork)));

        Assert.True(Assert.Single(implementations).IsSealed);
    }
}
