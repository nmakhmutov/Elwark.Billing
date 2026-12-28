using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class ProviderEventConfiguration : IEntityTypeConfiguration<ProviderEventRow>
{
    public void Configure(EntityTypeBuilder<ProviderEventRow> builder)
    {
        builder.ToTable("provider_events", table =>
        {
            table.HasCheckConstraint("ck_provider_events_kind", "kind BETWEEN 1 AND 4");
            table.HasCheckConstraint(
                "ck_provider_events_paid_columns",
                "kind <> 1 OR (checkout_id IS NOT NULL AND provider_item IS NOT NULL)"
            );
            table.HasCheckConstraint("ck_provider_events_declined_columns", "kind <> 2 OR checkout_id IS NOT NULL");
        });
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProviderId).IsRequired(true);
        builder.Property(x => x.ProviderEventId).IsRequired(true);
        builder.Property(x => x.Kind).IsRequired(true);
        builder.Property(x => x.ProviderOrderId).IsRequired(true);
        builder.Property(x => x.CheckoutId).IsRequired(false);
        builder.Property(x => x.RefundSequence).IsRequired(false);
        builder.Property(x => x.ProviderItem).IsRequired(false);
        builder.Property(x => x.AmountMinor).IsRequired(true);
        builder.Property(x => x.Currency).IsRequired(true);
        builder.Property(x => x.Status).IsRequired(true);
        builder.Property(x => x.ReviewReason).IsRequired(false);
        builder.Property(x => x.ReceivedAt).IsRequired(true);
        builder.Property(x => x.ProcessedAt).IsRequired(false);
        builder.Property(x => x.Attempts).IsRequired(true);
        builder.Property(x => x.NextAttemptAt).IsRequired(false);
        builder.Property(x => x.LeaseId).IsRequired(false);

        builder.HasIndex(x => x.CheckoutId);
        builder.HasIndex(x => new { x.ProviderId, x.ProviderEventId })
            .IsUnique();
        builder.HasIndex(x => new { x.ProviderId, x.ProviderOrderId });
        builder.HasIndex(x => new { x.NextAttemptAt, x.Id })
            .HasFilter("next_attempt_at IS NOT NULL");
        builder.HasIndex(x => new { x.ReceivedAt, x.Id })
            .HasFilter("status = 3");
    }
}
