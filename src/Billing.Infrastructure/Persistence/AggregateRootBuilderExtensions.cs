using Billing.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Billing.Infrastructure.Persistence;

internal static class AggregateRootBuilderExtensions
{
    extension<T>(EntityTypeBuilder<T> builder) where T : AggregateRoot
    {
        internal void ConfigureAggregateRoot()
        {
            builder.Ignore(x => x.DomainEvents);
            builder.Property(x => x.Version)
                .IsRequired(true)
                .IsRowVersion();
        }
    }

    extension(ComplexPropertyBuilder<Money> builder)
    {
        internal void ConfigureMoney()
        {
            builder.Property(x => x.MinorUnits)
                .IsRequired(true)
                .HasColumnName("amount_minor");
            builder.Property(x => x.Currency)
                .IsRequired(true)
                .HasColumnName("currency");
        }
    }
}
