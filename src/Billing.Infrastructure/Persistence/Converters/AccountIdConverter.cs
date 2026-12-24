using Billing.Domain;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Billing.Infrastructure.Persistence.Converters;

internal sealed class AccountIdConverter()
    : ValueConverter<AccountId, long>(id => id.Value, value => new AccountId(value));
