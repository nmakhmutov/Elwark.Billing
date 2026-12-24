using Billing.Domain.Checkouts;
using Billing.Domain.Offers;
using Billing.Domain.Orders;
using Billing.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace Billing.Infrastructure.Persistence;

internal static class DbUpdateExceptionExtensions
{
    extension(DbUpdateException exception)
    {
        public bool IsExpectedUniqueViolation(IModel model) =>
            exception.InnerException is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: { } name
            }
            && exception.Entries.Any(entry => entry.State is EntityState.Added or EntityState.Modified
                && (entry.Entity is Checkout
                    && (model.Matches(typeof(Checkout), name, nameof(Checkout.ProductId),
                            nameof(Checkout.AccountId), nameof(Checkout.IdempotencyKey))
                        || model.Matches(typeof(Checkout), name, nameof(Checkout.ProviderId),
                            nameof(Checkout.ProviderOrderId)))
                    || entry.Entity is ProviderEventRow
                    && model.Matches(typeof(ProviderEventRow), name, nameof(ProviderEventRow.ProviderId),
                        nameof(ProviderEventRow.ProviderEventId))
                    || entry.Entity is OfferPrice
                    && model.MatchesKey(typeof(OfferPrice), name)
                    || entry.Entity is Order
                    && model.Matches(typeof(Order), name, nameof(Order.ProviderId), nameof(Order.ProviderOrderId))));
    }

    extension(IModel model)
    {
        private bool MatchesKey(Type entity, string name) =>
            model.FindEntityType(entity)?.FindPrimaryKey()?.GetName() == name;

        private bool Matches(Type entity, string name, params string[] properties)
        {
            var mapped = model.FindEntityType(entity);
            var index = mapped?.FindIndex(properties.Select(property => mapped.FindProperty(property)!).ToArray());

            return index?.GetDatabaseName() == name;
        }
    }
}
