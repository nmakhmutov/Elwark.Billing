using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class FakeRefundConfiguration : IEntityTypeConfiguration<FakeRefund>
{
    public void Configure(EntityTypeBuilder<FakeRefund> builder)
    {
        builder.ToTable("fake_refunds");
        builder.HasKey(row => new { row.OrderId, row.Sequence });
        builder.Property(row => row.OrderId).IsRequired(true).ValueGeneratedNever();
        builder.Property(row => row.Sequence).IsRequired(true).ValueGeneratedNever();
        builder.Property(row => row.CheckoutId).IsRequired(true);
        builder.Property(row => row.ProviderOrderId).IsRequired(true);
        builder.Property(row => row.EventId).IsRequired(true);
        builder.ComplexProperty(row => row.Amount, amount => amount.ConfigureMoney());
    }
}
