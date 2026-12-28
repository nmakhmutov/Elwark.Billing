using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Billing.Domain;
using Billing.Domain.Checkouts;

namespace Billing.Infrastructure.Persistence;

internal readonly record struct AdvisoryLockKey(int Class, int Object)
{
    private const string CheckoutScope = "checkout";
    private const string OfferScope = "offer";
    private const string ProviderScope = "provider";
    private const string OrderScope = "order";
    private const char Separator = ':';

    public static AdvisoryLockKey ForRefundChecks(ProviderId provider) => From("refund-checks", provider);

    public static AdvisoryLockKey ForProviderEvent(ProviderId provider, ProviderEventId id) =>
        From("provider-event", provider, id);

    public static AdvisoryLockKey ForAccount(AccountId account) => From("account", account);

    public static AdvisoryLockKey ForAccountEvent(EventId eventId) => From("account-event", eventId);

    public static AdvisoryLockKey ForCheckout(ProductId product, AccountId account, IdempotencyKey idempotencyKey) =>
        From(CheckoutScope, product, account, idempotencyKey);

    public static AdvisoryLockKey ForOrder(ProviderId provider, ProviderOrderId orderId) =>
        From(OrderScope, provider, orderId);

    public static AdvisoryLockKey ForOffer(SkuId sku) =>
        From(OfferScope, sku);

    public static AdvisoryLockKey ForProvider(ProviderId provider) =>
        From(ProviderScope, provider);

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
