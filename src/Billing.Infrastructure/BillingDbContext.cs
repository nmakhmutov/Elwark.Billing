using Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure;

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
        builder.Properties<PaymentEventId>().HaveConversion<PaymentEventIdConverter>();
        builder.Properties<BillingEventId>().HaveConversion<BillingEventIdConverter>();
    }

    private sealed class AccountIdConverter()
        : ValueConverter<AccountId, long>(id => id.Value, value => new AccountId(value));

    private sealed class SkuIdConverter()
        : ValueConverter<SkuId, string>(id => id.Value, value => new SkuId(value));

    private sealed class ProductIdConverter()
        : ValueConverter<ProductId, string>(id => id.Value, value => new ProductId(value));

    private sealed class ProviderIdConverter()
        : ValueConverter<ProviderId, string>(id => id.Value, value => new ProviderId(value));

    private sealed class CheckoutIdConverter()
        : ValueConverter<CheckoutId, Guid>(id => id.Value, value => new CheckoutId(value));

    private sealed class OrderIdConverter()
        : ValueConverter<OrderId, Guid>(id => id.Value, value => new OrderId(value));

    private sealed class PriceIdConverter()
        : ValueConverter<PriceId, Guid>(id => id.Value, value => new PriceId(value));

    private sealed class PaymentEventIdConverter()
        : ValueConverter<PaymentEventId, Guid>(id => id.Value, value => new PaymentEventId(value));

    private sealed class BillingEventIdConverter()
        : ValueConverter<BillingEventId, Guid>(id => id.Value, value => new BillingEventId(value));
}
