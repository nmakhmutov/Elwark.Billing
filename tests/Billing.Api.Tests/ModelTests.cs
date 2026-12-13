using Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Tests;

public sealed class ModelTests
{
    [Fact]
    public void Migrations_CurrentModel_HasOneMatchingInitialSchema()
    {
        using var db = new BillingDbContextFactory().CreateDbContext([]);

        var migrations = db.Database.GetMigrations();

        Assert.EndsWith("_InitialSchema", Assert.Single(migrations));
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
