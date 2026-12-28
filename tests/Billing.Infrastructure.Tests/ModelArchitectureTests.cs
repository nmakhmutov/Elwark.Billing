using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Domain.Orders;
using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Billing.Infrastructure.Tests;

public sealed class ModelArchitectureTests
{
    private const string JsonbColumnType = "jsonb";
    private const string RowVersionColumn = "xmin";
    private const string SnakeCasePattern = "^[a-z][a-z0-9]*(_[a-z0-9]+)*$";

    [Fact]
    public void Model_AllTablesColumnsKeysAndIndexes_UseSnakeCase()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.GetService<IDesignTimeModel>().Model;

        var names = SchemaNames(model).ToList();

        Assert.NotEmpty(names);
        Assert.All(names, name => Assert.Matches(SnakeCasePattern, name));
    }

    [Fact]
    public void Model_Tables_ContainOnlyBillingTables()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.GetService<IDesignTimeModel>().Model;

        var tables = model.GetEntityTypes()
            .Select(entity => entity.GetTableName())
            .Order(StringComparer.Ordinal);

        Assert.Equal(
            [
                "account_deletion_jobs",
                "account_deletion_receipts",
                "checkouts",
                "fake_refunds",
                "manual_refund_attempts",
                "offer_prices",
                "offers",
                "orders",
                "outbox",
                "provider_events",
                "provider_items",
                "providers",
                "refund_check_limits"
            ],
            tables
        );
    }

    [Fact]
    public void Model_AllProperties_HaveExplicitRequiredness()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.GetService<IDesignTimeModel>().Model;

        var implicitProperties = Properties(model)
            .Cast<IConventionProperty>()
            .Where(property => property.GetIsNullableConfigurationSource() != ConfigurationSource.Explicit)
            .Select(property => $"{property.DeclaringType.DisplayName()}.{property.Name}")
            .ToList();

        Assert.Empty(implicitProperties);
    }

    [Fact]
    public void Model_JsonbProperties_UseTypedValuesWithoutConverters()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.GetService<IDesignTimeModel>().Model;

        var properties = Properties(model)
            .Where(property => property.GetColumnType() == JsonbColumnType)
            .ToList();

        Assert.NotEmpty(properties);
        Assert.All(properties, property =>
        {
            Assert.NotEqual(typeof(string), property.ClrType);
            Assert.Null(property.GetRelationalTypeMapping().Converter);
        });
    }

    [Fact]
    public void Model_ConcurrencyTokens_AreXminOfRootRows()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);
        var model = context.GetService<IDesignTimeModel>().Model;

        var tokens = Properties(model)
            .Where(property => property.IsConcurrencyToken)
            .Select(property => (property.DeclaringType.ClrType, property.GetColumnName()))
            .OrderBy(token => token.ClrType.Name, StringComparer.Ordinal);

        Assert.Equal(
            [
                (typeof(Checkout), RowVersionColumn),
                (typeof(Offer), RowVersionColumn),
                (typeof(Order), RowVersionColumn),
                (typeof(PaymentProvider), RowVersionColumn)
            ],
            tokens
        );
    }

    [Fact]
    public void Migrations_CurrentModel_HasOneMatchingInitialSchema()
    {
        using var context = new BillingDbContextFactory().CreateDbContext([]);

        var migrations = context.Database.GetMigrations();

        Assert.EndsWith("_InitialSchema", Assert.Single(migrations));
        Assert.False(context.Database.HasPendingModelChanges());
    }

    private static IEnumerable<IProperty> Properties(IModel model) =>
        model
            .GetEntityTypes()
            .SelectMany(entity => entity
                .GetDeclaredProperties()
                .Concat(entity
                    .GetDeclaredComplexProperties()
                    .SelectMany(complex => complex.ComplexType.GetDeclaredProperties())));

    private static IEnumerable<string> SchemaNames(IModel model)
    {
        var entities = model.GetEntityTypes().ToList();
        var tables = entities.Select(entity => entity.GetTableName()!);
        var columns = Properties(model).Select(property => property.GetColumnName());
        var keys = entities
            .SelectMany(entity => entity.GetKeys())
            .Select(key => key.GetName()!);
        var indexes = entities
            .SelectMany(entity => entity.GetIndexes())
            .Select(index => index.GetDatabaseName()!);
        var foreignKeys = entities
            .SelectMany(entity => entity.GetForeignKeys())
            .Select(key => key.GetConstraintName()!);

        return tables
            .Concat(columns)
            .Concat(keys)
            .Concat(indexes)
            .Concat(foreignKeys);
    }
}
