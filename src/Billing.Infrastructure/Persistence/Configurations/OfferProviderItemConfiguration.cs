using Billing.Domain.Offers;
using Billing.Domain.PaymentProviders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OfferProviderItemConfiguration : IEntityTypeConfiguration<OfferProviderItem>
{
    public void Configure(EntityTypeBuilder<OfferProviderItem> builder)
    {
        builder.ToTable("provider_items");
        builder.HasKey(x => new { x.PriceId, x.ProviderId });
        builder.Property(x => x.PriceId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProviderId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Item).IsRequired(true).HasColumnName("provider_item");
        builder.Property(x => x.Active).IsRequired(true);
        builder.Property(x => x.Priority).IsRequired(true);

        builder.HasOne<PaymentProvider>()
            .WithMany()
            .HasForeignKey(x => x.ProviderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProviderId, x.Item });
    }
}
