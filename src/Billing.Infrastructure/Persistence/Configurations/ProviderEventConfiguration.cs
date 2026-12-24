using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class ProviderEventConfiguration : IEntityTypeConfiguration<ProviderEventRow>
{
    public void Configure(EntityTypeBuilder<ProviderEventRow> builder)
    {
        builder.ToTable("provider_events");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.ProviderId).IsRequired(true);
        builder.Property(x => x.ProviderEventId).IsRequired(true);
        builder.Property(x => x.OrderId).IsRequired(true);
        builder.Property(x => x.Status).IsRequired(true);
        builder.Property(x => x.Payload).IsRequired(true).HasColumnType("jsonb");
        builder.Property(x => x.ReceivedAt).IsRequired(true);
        builder.Property(x => x.Attempts).IsRequired(true);
        builder.Property(x => x.NextAttemptAt).IsRequired(false);

        builder.HasIndex(x => new { x.ProviderId, x.ProviderEventId })
            .IsUnique();
        builder.HasIndex(x => x.OrderId);
        builder.HasIndex(x => new { x.NextAttemptAt, x.Id })
            .HasFilter("next_attempt_at IS NOT NULL");
    }
}
