using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Billing.Domain;

namespace Billing.Infrastructure.Persistence.Entities;

internal sealed class AccountDeletionReceipt
{
    private AccountDeletionReceipt() { }

    public EventId EventId { get; private set; }
    public byte[] AccountFingerprint { get; private set; } = [];
    public DateTimeOffset OccurredAt { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    public static AccountDeletionReceipt Create(
        EventId eventId, AccountId accountId, DateTimeOffset occurredAt, DateTimeOffset receivedAt
    ) => new()
    {
        EventId = eventId,
        AccountFingerprint = Fingerprint(accountId),
        OccurredAt = occurredAt,
        ReceivedAt = receivedAt
    };

    public bool Matches(AccountId accountId, DateTimeOffset occurredAt) =>
        OccurredAt == occurredAt && AccountFingerprint.AsSpan().SequenceEqual(Fingerprint(accountId));

    internal static byte[] Fingerprint(AccountId accountId)
    {
        var input = string.Create(
            CultureInfo.InvariantCulture,
            $"elwark.billing.account-deletion.v1/{accountId.Value}"
        );

        return SHA256.HashData(Encoding.UTF8.GetBytes(input));
    }
}
