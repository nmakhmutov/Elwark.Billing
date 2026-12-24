using Billing.Domain.Offers;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OfferPriceConfiguration : IEntityTypeConfiguration<OfferPrice>
{
    public void Configure(EntityTypeBuilder<OfferPrice> builder)
    {
        builder.ToTable("offer_prices");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Sku).IsRequired(true);
        builder.ComplexProperty(x => x.Price, price => price.ConfigureMoney());
        builder.Property(x => x.Country).IsRequired(false);
        builder.Property(x => x.Active).IsRequired(true);
        builder.Property(x => x.UpdatedAt).IsRequired(true);

        builder.HasMany(x => x.ProviderItems)
            .WithOne()
            .HasForeignKey(x => x.PriceId);
        builder.HasIndex(x => new { x.Sku, x.Country })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("active");
    }
}
