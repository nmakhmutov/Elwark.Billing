using Billing.Domain;

namespace Billing.Application;

public sealed record WriteOperator(
    AccountId ActorId,
    Guid SessionId,
    DateTimeOffset VerifiedAt,
    DateTimeOffset ExpiresAt,
    bool IsAdmin,
    bool HasWriteScope,
    bool IsDelegated
)
{
    public bool CanWrite(DateTimeOffset now) =>
        ActorId != default
        && SessionId != Guid.Empty
        && IsAdmin
        && HasWriteScope
        && IsDelegated
        && ExpiresAt > now
        && VerifiedAt <= now
        && now - VerifiedAt <= TimeSpan.FromMinutes(2);
}
