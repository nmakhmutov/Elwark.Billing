using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class OfferPriceConfiguration : IEntityTypeConfiguration<OfferPriceRow>
{
    public void Configure(EntityTypeBuilder<OfferPriceRow> builder)
    {
        builder.ToTable("offer_prices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.Sku).HasColumnName("sku");
        builder.Property(x => x.AmountMinor).HasColumnName("amount_minor");
        builder.Property(x => x.Currency).HasColumnName("currency");
        builder.Property(x => x.Country).HasColumnName("country");
        builder.Property(x => x.Active).HasColumnName("active");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();

        builder.HasOne<OfferRow>()
            .WithMany()
            .HasForeignKey(x => x.Sku)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.Sku, x.Currency, x.Country })
            .IsUnique()
            .AreNullsDistinct(false);
    }
}
