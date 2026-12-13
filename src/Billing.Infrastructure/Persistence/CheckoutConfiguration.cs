using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class CheckoutConfiguration : IEntityTypeConfiguration<CheckoutRow>
{
    public void Configure(EntityTypeBuilder<CheckoutRow> builder)
    {
        builder.ToTable("checkouts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.AccountId).HasColumnName("account_id");
        builder.Property(x => x.ProductId).HasColumnName("product_id");
        builder.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key");
        builder.Property(x => x.Sku).HasColumnName("sku");
        builder.Property(x => x.PriceId).HasColumnName("price_id");
        builder.Property(x => x.AmountMinor).HasColumnName("amount_minor");
        builder.Property(x => x.Currency).HasColumnName("currency");
        builder.Property(x => x.Attributes).HasColumnName("attributes").HasColumnType("jsonb");
        builder.Property(x => x.ProviderId).HasColumnName("provider_id");
        builder.Property(x => x.ProviderItem).HasColumnName("provider_item");
        builder.Property(x => x.ReturnUrl).HasColumnName("return_url");
        builder.Property(x => x.Url).HasColumnName("url");
        builder.Property(x => x.Status).HasColumnName("status");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.ExpiresAt).HasColumnName("expires_at");
        builder.Property(x => x.SupersededAt).HasColumnName("superseded_at");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();

        builder.HasIndex(x => new { x.ProductId, x.AccountId, x.IdempotencyKey })
            .IsUnique()
            .HasFilter("superseded_at IS NULL");
        builder.HasIndex(x => x.ExpiresAt)
            .HasFilter("url IS NOT NULL");
    }
}
