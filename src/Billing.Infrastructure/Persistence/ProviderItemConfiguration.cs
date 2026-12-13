using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class ProviderItemConfiguration : IEntityTypeConfiguration<ProviderItemRow>
{
    public void Configure(EntityTypeBuilder<ProviderItemRow> builder)
    {
        builder.ToTable("provider_items");
        builder.HasKey(x => new { x.PriceId, x.ProviderId });
        builder.Property(x => x.PriceId).HasColumnName("price_id").ValueGeneratedNever();
        builder.Property(x => x.ProviderId).HasColumnName("provider_id").ValueGeneratedNever();
        builder.Property(x => x.ProviderItem).HasColumnName("provider_item");
        builder.Property(x => x.Active).HasColumnName("active");
        builder.Property(x => x.Priority).HasColumnName("priority");

        builder.HasOne<OfferPriceRow>()
            .WithMany()
            .HasForeignKey(x => x.PriceId);
        builder.HasOne<ProviderRow>()
            .WithMany()
            .HasForeignKey(x => x.ProviderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProviderId, x.ProviderItem });
    }
}
