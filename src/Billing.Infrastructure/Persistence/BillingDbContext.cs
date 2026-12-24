using Billing.Domain;
using Billing.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;

namespace Billing.Infrastructure.Persistence;

public sealed class BillingDbContext(DbContextOptions<BillingDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder builder) =>
        builder.ApplyConfigurationsFromAssembly(typeof(BillingDbContext).Assembly);

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<AccountId>().HaveConversion<AccountIdConverter>();
        builder.Properties<SkuId>().HaveConversion<SkuIdConverter>();
        builder.Properties<ProductId>().HaveConversion<ProductIdConverter>();
        builder.Properties<ProviderId>().HaveConversion<ProviderIdConverter>();
        builder.Properties<CheckoutId>().HaveConversion<CheckoutIdConverter>();
        builder.Properties<OrderId>().HaveConversion<OrderIdConverter>();
        builder.Properties<PriceId>().HaveConversion<PriceIdConverter>();
        builder.Properties<EventId>().HaveConversion<EventIdConverter>();
    }
}
