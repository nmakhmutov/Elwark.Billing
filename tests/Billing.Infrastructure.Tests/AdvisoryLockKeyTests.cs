using Billing.Domain;
using Billing.Domain.Checkouts;
using Billing.Infrastructure.Persistence;

namespace Billing.Infrastructure.Tests;

public sealed class AdvisoryLockKeyTests
{
    private static readonly IdempotencyKey Request = new("request");
    private static readonly ProductId Product = new("fit");
    private static readonly AccountId Account = new(42);

    [Fact]
    public void ForCheckout_SameNaturalKey_ReturnsSameKey()
    {
        var expected = AdvisoryLockKey.ForCheckout(Product, Account, Request);

        var key = AdvisoryLockKey.ForCheckout(Product, Account, Request);

        Assert.Equal(expected, key);
    }

    [Fact]
    public void ForCheckout_DifferentAccount_ReturnsDifferentKey()
    {
        var other = AdvisoryLockKey.ForCheckout(Product, new AccountId(43), Request);

        var key = AdvisoryLockKey.ForCheckout(Product, Account, Request);

        Assert.NotEqual(other, key);
    }
}
