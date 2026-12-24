using Billing.Domain.PaymentProviders;
using Billing.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class PaymentProviderConfiguration : IEntityTypeConfiguration<PaymentProvider>
{
    public void Configure(EntityTypeBuilder<PaymentProvider> builder)
    {
        builder.ToTable("providers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Enabled).IsRequired(true);
        builder.Property(x => x.Priority).IsRequired(true);
        builder.Property(x => x.Currencies)
            .IsRequired(true)
            .HasConversion(new CurrencyArrayConverter(), new CurrencyArrayComparer());
        builder.Property(x => x.SecretReference).IsRequired(false);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.ConfigureAggregateRoot();
    }
}
