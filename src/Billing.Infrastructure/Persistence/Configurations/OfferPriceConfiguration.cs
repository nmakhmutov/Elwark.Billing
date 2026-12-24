using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OfferPriceConfiguration : IEntityTypeConfiguration<OfferPriceRow>
{
    public void Configure(EntityTypeBuilder<OfferPriceRow> builder)
    {
        builder.ToTable("offer_prices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Sku).IsRequired(true);
        builder.Property(x => x.AmountMinor).IsRequired(true);
        builder.Property(x => x.Currency).IsRequired(true);
        builder.Property(x => x.Country).IsRequired(false);
        builder.Property(x => x.Active).IsRequired(true);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.Property(x => x.Version).IsRequired(true).IsRowVersion();

        builder.HasOne<OfferRow>()
            .WithMany()
            .HasForeignKey(x => x.Sku)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Sku, x.Currency, x.Country })
            .IsUnique()
            .AreNullsDistinct(false);
    }
}
