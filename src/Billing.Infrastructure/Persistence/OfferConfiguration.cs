using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class OfferConfiguration : IEntityTypeConfiguration<OfferRow>
{
    public void Configure(EntityTypeBuilder<OfferRow> builder)
    {
        builder.ToTable("offers");
        builder.HasKey(x => x.Sku);
        builder.Property(x => x.Sku).HasColumnName("sku").ValueGeneratedNever();
        builder.Property(x => x.ProductId).HasColumnName("product_id");
        builder.Property(x => x.Attributes).HasColumnName("attributes").HasColumnType("jsonb");
        builder.Property(x => x.Active).HasColumnName("active");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();

        builder.HasIndex(x => new { x.ProductId, x.Active, x.Sku });
    }
}
