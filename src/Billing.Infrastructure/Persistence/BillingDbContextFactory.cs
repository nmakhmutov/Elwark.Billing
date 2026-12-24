using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Billing.Infrastructure.Persistence;

internal sealed class BillingDbContextFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    private const string DesignTimeConnection = "Host=localhost;Database=billing_design";

    public BillingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillingDbContext>();
        options.UseBillingPersistence(DesignTimeConnection);

        return new BillingDbContext(options.Options);
    }
}
