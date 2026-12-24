using DomainAccountId = Billing.Domain.AccountId;

namespace Elwark.Contracts.Common.V1;

public sealed partial class AccountId
{
    public static AccountId From(DomainAccountId id) =>
        new() { Value = id.Value };

    public static DomainAccountId ToDomain(AccountId? id) =>
        id is { Value: > 0 } ? new DomainAccountId(id.Value) : throw "account_id".ToInvalidArgument();
}
