using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Billing.Domain;

namespace Billing.Infrastructure.Persistence;

internal readonly record struct AdvisoryLockKey(int Class, int Object)
{
    private const string CheckoutScope = "checkout";
    private const char Separator = ':';

    public static AdvisoryLockKey ForCheckout(ProductId product, AccountId account, string idempotencyKey) =>
        From(CheckoutScope, product, account, idempotencyKey);

    private static AdvisoryLockKey From(string scope, params ReadOnlySpan<object> parts)
    {
        var builder = new StringBuilder(scope);
        foreach (var part in parts)
            builder.Append(Separator).Append(FormattableString.Invariant($"{part}"));

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));

        return new AdvisoryLockKey(
            BinaryPrimitives.ReadInt32BigEndian(hash),
            BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(sizeof(int)))
        );
    }
}
