using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence.Configurations;

internal sealed class ProviderConfiguration : IEntityTypeConfiguration<ProviderRow>
{
    public void Configure(EntityTypeBuilder<ProviderRow> builder)
    {
        builder.ToTable("providers");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).IsRequired(true).ValueGeneratedNever();
        builder.Property(x => x.Enabled).IsRequired(true);
        builder.Property(x => x.Priority).IsRequired(true);
        builder.Property(x => x.Currencies).IsRequired(true);
        builder.Property(x => x.SecretReference).IsRequired(false);
        builder.Property(x => x.UpdatedAt).IsRequired(true);
        builder.Property(x => x.Version).IsRequired(true).IsRowVersion();
    }
}
