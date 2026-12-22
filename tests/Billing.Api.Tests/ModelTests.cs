using Billing.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace Billing.Api.Tests;

public sealed class ModelTests
{
    [Fact]
    public void Model_JsonbProperties_UseTypedValuesWithoutConverters()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.Model;

        var properties = model.GetEntityTypes().SelectMany(entity => entity.GetProperties())
            .Where(property => property.GetColumnType() == "jsonb")
            .ToList();

        Assert.NotEmpty(properties);
        Assert.All(properties, property =>
        {
            Assert.NotEqual(typeof(string), property.ClrType);
            Assert.Null(property.GetRelationalTypeMapping().Converter);
        });
    }

    [Fact]
    public void Migrations_CurrentModel_HasOneMatchingInitialSchema()
    {
        using var db = new BillingDbContextFactory().CreateDbContext([]);

        var migrations = db.Database.GetMigrations();

        Assert.EndsWith("_InitialSchema", Assert.Single(migrations));
        Assert.False(db.Database.HasPendingModelChanges());
    }
}
