using System.ComponentModel;

namespace Billing.Worker.Security;

[ImmutableObject(true)]
internal sealed record MachineToken(string Value, DateTimeOffset ExpiresAt);
