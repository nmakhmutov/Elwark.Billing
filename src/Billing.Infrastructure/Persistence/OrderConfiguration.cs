using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<OrderRow>
{
    public void Configure(EntityTypeBuilder<OrderRow> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.CheckoutId).HasColumnName("checkout_id");
        builder.Property(x => x.AccountId).HasColumnName("account_id");
        builder.Property(x => x.ProductId).HasColumnName("product_id");
        builder.Property(x => x.Sku).HasColumnName("sku");
        builder.Property(x => x.PriceId).HasColumnName("price_id");
        builder.Property(x => x.AmountMinor).HasColumnName("amount_minor");
        builder.Property(x => x.Currency).HasColumnName("currency");
        builder.Property(x => x.Attributes).HasColumnName("attributes").HasColumnType("jsonb");
        builder.Property(x => x.ProviderId).HasColumnName("provider_id");
        builder.Property(x => x.ProviderItem).HasColumnName("provider_item");
        builder.Property(x => x.ProviderOrderId).HasColumnName("provider_order_id");
        builder.Property(x => x.Status).HasColumnName("status");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at");
        builder.Property(x => x.PurchasedAt).HasColumnName("purchased_at");
        builder.Property(x => x.ReversedAt).HasColumnName("reversed_at");
        builder.Property(x => x.ReceiptUrl).HasColumnName("receipt_url");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsConcurrencyToken();

        builder.HasOne<CheckoutRow>()
            .WithMany()
            .HasForeignKey(x => x.CheckoutId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProviderId, x.ProviderOrderId })
            .IsUnique();
        builder.HasIndex(x => new { x.AccountId, x.PurchasedAt, x.Id });
    }
}
