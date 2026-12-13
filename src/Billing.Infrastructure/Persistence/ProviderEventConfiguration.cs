using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal sealed class ProviderEventConfiguration : IEntityTypeConfiguration<ProviderEventRow>
{
    public void Configure(EntityTypeBuilder<ProviderEventRow> builder)
    {
        builder.ToTable("provider_events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.ProviderId).HasColumnName("provider_id");
        builder.Property(x => x.ProviderEventId).HasColumnName("provider_event_id");
        builder.Property(x => x.OrderId).HasColumnName("order_id");
        builder.Property(x => x.Status).HasColumnName("status");
        builder.Property(x => x.Payload).HasColumnName("payload").HasColumnType("jsonb");
        builder.Property(x => x.ReceivedAt).HasColumnName("received_at");
        builder.Property(x => x.Attempts).HasColumnName("attempts");
        builder.Property(x => x.NextAttemptAt).HasColumnName("next_attempt_at");

        builder.HasIndex(x => new { x.ProviderId, x.ProviderEventId })
            .IsUnique();
        builder.HasIndex(x => x.OrderId);
        builder.HasIndex(x => new { x.NextAttemptAt, x.Id })
            .HasFilter("next_attempt_at IS NOT NULL");
    }
}
