using Billing.Domain;
using Billing.Infrastructure.Persistence;

namespace Billing.Infrastructure.Tests;

public sealed class AdvisoryLockKeyTests
{
    private const string IdempotencyKey = "request";
    private static readonly ProductId Product = new("fit");
    private static readonly AccountId Account = new(42);

    [Fact]
    public void ForCheckout_SameNaturalKey_ReturnsSameKey()
    {
        var expected = AdvisoryLockKey.ForCheckout(Product, Account, IdempotencyKey);

        var key = AdvisoryLockKey.ForCheckout(Product, Account, IdempotencyKey);

        Assert.Equal(expected, key);
    }

    [Fact]
    public void ForCheckout_DifferentAccount_ReturnsDifferentKey()
    {
        var other = AdvisoryLockKey.ForCheckout(Product, new AccountId(43), IdempotencyKey);

        var key = AdvisoryLockKey.ForCheckout(Product, Account, IdempotencyKey);

        Assert.NotEqual(other, key);
    }
}
