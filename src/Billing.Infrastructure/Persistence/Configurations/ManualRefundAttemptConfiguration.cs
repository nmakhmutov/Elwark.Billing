using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence.Converters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class ManualRefundAttemptConfiguration : IEntityTypeConfiguration<ManualRefundAttempt>
{
    public void Configure(EntityTypeBuilder<ManualRefundAttempt> builder)
    {
        builder.ToTable("manual_refund_attempts", table =>
        {
            table.HasCheckConstraint(
                "ck_manual_refund_attempts_confirmation",
                "(confirmation_reason IS NULL AND confirmed_by IS NULL AND confirmed_at IS NULL"
                + " AND (confirmation_id IS NULL OR (outcome = 3 AND confirmation_id <> ''"
                + " AND resolved_at IS NOT NULL)))"
                + " OR (confirmation_id IS NOT NULL AND confirmation_id <> '' AND confirmation_reason IS NOT NULL"
                + " AND confirmed_by IS NOT NULL AND confirmed_by > 0 AND confirmed_at IS NOT NULL)"
            );
            table.HasCheckConstraint("ck_manual_refund_attempts_sequence", "sequence > 0");
            table.HasCheckConstraint("ck_manual_refund_attempts_actor_id", "actor_id > 0");
            table.HasCheckConstraint("ck_manual_refund_attempts_outcome", "outcome BETWEEN 1 AND 4");
        });
        builder.HasKey(x => new { x.OrderId, x.Sequence });
        builder.HasIndex(x => x.ConfirmationId).HasFilter("confirmation_id IS NOT NULL");
        builder.Property(x => x.OrderId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Sequence).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ActorId).IsRequired(true);
        builder.Property(x => x.Reason)
            .HasConversion<ManualRefundReasonConverter>()
            .IsRequired(true)
            .HasMaxLength(ManualRefundReason.MaxLength);
        builder.Property(x => x.RequestedAt).IsRequired(true);
        builder.Property(x => x.Outcome).IsRequired(true);
        builder.Property(x => x.ResolvedAt).IsRequired(false);
        builder.Property(x => x.ConfirmationId).IsRequired(false);
        builder.Property(x => x.ConfirmationReason)
            .HasConversion<ManualRefundReasonConverter>()
            .IsRequired(false)
            .HasMaxLength(ManualRefundReason.MaxLength);
        builder.Property(x => x.ConfirmedBy).IsRequired(false);
        builder.Property(x => x.ConfirmedAt).IsRequired(false);
    }
}
