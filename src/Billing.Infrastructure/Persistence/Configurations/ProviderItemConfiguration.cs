using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class ProviderItemConfiguration : IEntityTypeConfiguration<ProviderItemRow>
{
    public void Configure(EntityTypeBuilder<ProviderItemRow> builder)
    {
        builder.ToTable("provider_items");
        builder.HasKey(x => new { x.PriceId, x.ProviderId });
        builder.Property(x => x.PriceId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProviderId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProviderItem).IsRequired(true);
        builder.Property(x => x.Active).IsRequired(true);
        builder.Property(x => x.Priority).IsRequired(true);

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
