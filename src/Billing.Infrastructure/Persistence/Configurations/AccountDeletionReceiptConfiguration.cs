using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class AccountDeletionReceiptConfiguration : IEntityTypeConfiguration<AccountDeletionReceipt>
{
    public void Configure(EntityTypeBuilder<AccountDeletionReceipt> builder)
    {
        builder.ToTable("account_deletion_receipts");
        builder.HasKey(x => x.EventId);
        builder.Property(x => x.EventId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.AccountFingerprint).IsRequired(true);
        builder.Property(x => x.OccurredAt).IsRequired(true);
        builder.Property(x => x.ReceivedAt).IsRequired(true);
        builder.HasIndex(x => x.ReceivedAt);
        builder.HasIndex(x => x.AccountFingerprint);
    }
}
