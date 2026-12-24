using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class CheckoutConfiguration : IEntityTypeConfiguration<CheckoutRow>
{
    public void Configure(EntityTypeBuilder<CheckoutRow> builder)
    {
        builder.ToTable("checkouts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.AccountId).IsRequired(true);
        builder.Property(x => x.ProductId).IsRequired(true);
        builder.Property(x => x.IdempotencyKey).IsRequired(true);
        builder.Property(x => x.Sku).IsRequired(true);
        builder.Property(x => x.PriceId).IsRequired(true);
        builder.Property(x => x.AmountMinor).IsRequired(true);
        builder.Property(x => x.Currency).IsRequired(true);
        builder.Property(x => x.Attributes).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.ProviderId).IsRequired(true);
        builder.Property(x => x.ProviderItem).IsRequired(true);
        builder.Property(x => x.ReturnUrl).IsRequired(true);
        builder.Property(x => x.Url).IsRequired(false);
        builder.Property(x => x.Status).IsRequired(true);
        builder.Property(x => x.CreatedAt).IsRequired(true);
        builder.Property(x => x.ExpiresAt).IsRequired(true);
        builder.Property(x => x.SupersededAt).IsRequired(false);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.Property(x => x.Version).IsRequired(true).IsRowVersion();

        builder.HasIndex(x => new { x.ProductId, x.AccountId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("superseded_at IS NULL");
        builder.HasIndex(x => x.ExpiresAt)
            .HasFilter("url IS NOT NULL");
    }
}
