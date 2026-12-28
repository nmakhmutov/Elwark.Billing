using Billing.Domain.Checkouts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class CheckoutConfiguration : IEntityTypeConfiguration<Checkout>
{
    public void Configure(EntityTypeBuilder<Checkout> builder)
    {
        builder.ToTable("checkouts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.AccountId).IsRequired(true);
        builder.Property(x => x.ProductId).IsRequired(true);
        builder.Property(x => x.IdempotencyKey).IsRequired(false);
        builder.Property(x => x.Sku).IsRequired(true);
        builder.Property(x => x.Country).IsRequired(false);
        builder.Property(x => x.ReturnUrl).IsRequired(false);
        builder.Property(x => x.PriceId).IsRequired(true);
        builder.ComplexProperty(x => x.Price, price => price.ConfigureMoney());
        builder.Property(x => x.Attributes).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.ProviderId).IsRequired(true);
        builder.Property(x => x.ProviderItem).IsRequired(true);
        builder.Property(x => x.Url).IsRequired(false);
        builder.Property(x => x.Status).IsRequired(true);
        builder.Property(x => x.CreatedAt).IsRequired(true);
        builder.Property(x => x.ExpiresAt).IsRequired(true);
        builder.Property(x => x.SupersededAt).IsRequired(false);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.Property(x => x.ProviderOrderId).IsRequired(false);
        builder.Property(x => x.DeclinedAt).IsRequired(false);
        builder.ConfigureAggregateRoot();

        builder.HasIndex(x => x.AccountId);
        builder.HasIndex(x => new { x.ProductId, x.AccountId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("superseded_at IS NULL");
        builder.HasIndex(x => new { x.ProviderId, x.ProviderOrderId })
            .IsUnique()
            .HasFilter("provider_order_id IS NOT NULL");
        builder.HasIndex(x => x.ExpiresAt)
            .HasFilter("url IS NOT NULL");
    }
}
