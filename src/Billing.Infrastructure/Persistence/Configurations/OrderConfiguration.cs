using Billing.Domain.Checkouts;
using Billing.Domain.Orders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> builder)
    {
        builder.ToTable("orders");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.CheckoutId).IsRequired(true);
        builder.Property(x => x.AccountId).IsRequired(true);
        builder.Property(x => x.ProductId).IsRequired(true);
        builder.Property(x => x.Sku).IsRequired(true);
        builder.Property(x => x.PriceId).IsRequired(true);
        builder.ComplexProperty(x => x.Price, price => price.ConfigureMoney());
        builder.Property(x => x.Attributes).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.ProviderId).IsRequired(true);
        builder.Property(x => x.ProviderItem).IsRequired(true);
        builder.Property(x => x.ProviderOrderId).IsRequired(true);
        builder.Property(x => x.Status).IsRequired(true);
        builder.Property(x => x.ReversalReason).IsRequired(false);
        builder.Property(x => x.CreatedAt).IsRequired(true);
        builder.Property(x => x.PurchasedAt).IsRequired(false);
        builder.Property(x => x.ReversedAt).IsRequired(false);
        builder.Property(x => x.RefundRequestedAt).IsRequired(false);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.ConfigureAggregateRoot();

        builder.HasOne<Checkout>()
            .WithMany()
            .HasForeignKey(x => x.CheckoutId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.ProviderId, x.ProviderOrderId })
            .IsUnique();
        builder.HasIndex(x => new { x.AccountId, x.PurchasedAt, x.Id });
    }
}
