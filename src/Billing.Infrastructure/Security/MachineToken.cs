using System.ComponentModel;

namespace Billing.Infrastructure.Security;

[ImmutableObject(true)]
internal sealed record MachineToken(string Value, DateTimeOffset ExpiresAt);
