using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class OutboxConfiguration : IEntityTypeConfiguration<OutboxRow>
{
    public void Configure(EntityTypeBuilder<OutboxRow> builder)
    {
        builder.ToTable("outbox");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProductId).IsRequired(true);
        builder.Property(x => x.OrderId).IsRequired(true);
        builder.Property(x => x.EventType).IsRequired(true);
        builder.Property(x => x.Payload).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.OccurredAt).IsRequired(true);
        builder.Property(x => x.Attempts).IsRequired(true);
        builder.Property(x => x.NextAttemptAt).IsRequired(true);
        builder.Property(x => x.Sequence).IsRequired(true).UseIdentityAlwaysColumn();
        builder.Property(x => x.LeaseId).IsRequired(false);

        builder.HasOne<Order>()
            .WithMany()
            .HasForeignKey(x => x.OrderId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.OrderId, x.EventType })
            .IsUnique();
        builder.HasIndex(x => new { x.OrderId, x.Sequence });
        builder.HasIndex(x => new { x.ProductId, x.NextAttemptAt, x.Sequence });
    }
}
