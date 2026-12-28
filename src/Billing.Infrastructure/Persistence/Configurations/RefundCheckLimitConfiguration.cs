using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class RefundCheckLimitConfiguration : IEntityTypeConfiguration<RefundCheckLimit>
{
    public void Configure(EntityTypeBuilder<RefundCheckLimit> builder)
    {
        builder.ToTable("refund_check_limits");
        builder.HasKey(row => row.ProviderId);
        builder.Property(row => row.ProviderId).IsRequired(true).ValueGeneratedNever();
        builder.Property(row => row.AvailableAt).IsRequired(true);
        builder.Property(row => row.Lease).IsRequired(false);
        builder.Property(row => row.LeaseUntil).IsRequired(false);
    }
}
