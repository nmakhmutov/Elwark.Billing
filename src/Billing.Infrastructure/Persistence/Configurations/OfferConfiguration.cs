using Billing.Domain.Offers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OfferConfiguration : IEntityTypeConfiguration<Offer>
{
    public void Configure(EntityTypeBuilder<Offer> builder)
    {
        builder.ToTable("offers");
        builder.HasKey(x => x.Sku);
        builder.Property(x => x.Sku).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProductId).IsRequired(true);
        builder.Property(x => x.Attributes).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.Active).IsRequired(true);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.ConfigureAggregateRoot();

        builder.HasMany(x => x.Prices)
            .WithOne()
            .HasForeignKey(x => x.Sku)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProductId, x.Active, x.Sku });
    }
}
