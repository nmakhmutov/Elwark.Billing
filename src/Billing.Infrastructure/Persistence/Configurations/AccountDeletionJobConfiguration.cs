using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class AccountDeletionJobConfiguration : IEntityTypeConfiguration<AccountDeletionJob>
{
    public void Configure(EntityTypeBuilder<AccountDeletionJob> builder)
    {
        builder.ToTable("account_deletion_jobs");
        builder.HasKey(x => x.AccountId);
        builder.Property(x => x.AccountId).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.LeaseId).IsRequired(false);
        builder.Property(x => x.NextAttemptAt).IsRequired(true);
        builder.HasIndex(x => new { x.NextAttemptAt, x.AccountId });
        builder.Property(x => x.CreatedAt).IsRequired(true);
    }
}
