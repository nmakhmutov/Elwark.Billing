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
        builder.Property(x => x.AccountId).IsRequired(false);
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
        builder.Property(x => x.RefundCheckStatus).IsRequired(true).HasDefaultValue(RefundCheckStatus.None);
        builder.Property(x => x.RefundReviewReason).IsRequired(false);
        builder.Property(x => x.NextRefundCheckAt).IsRequired(false);
        builder.Property(x => x.LastRefundCheckAt).IsRequired(false);
        builder.Property(x => x.RefundCheckLease).IsRequired(false);
        builder.Property(x => x.RefundLeaseUntil).IsRequired(false);
        builder.HasIndex(x => new { x.ProviderId, x.NextRefundCheckAt, x.Id }).HasFilter("next_refund_check_at IS NOT NULL");
        builder.HasIndex(x => new { x.RefundCheckStatus, x.RefundRequestedAt, x.Id }).HasFilter("refund_check_status <> 0");
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.ConfigureAggregateRoot();

        builder.HasMany(x => x.ManualRefundAttempts)
            .WithOne()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(x => x.CheckoutId);
        builder.HasIndex(x => new { x.ProviderId, x.ProviderOrderId })
            .IsUnique();
        builder.HasIndex(x => new { x.AccountId, x.PurchasedAt, x.Id });
    }
}
