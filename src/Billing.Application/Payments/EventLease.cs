using Billing.Domain;

namespace Billing.Application.Payments;

public sealed record EventLease(LeaseId Id, DateTimeOffset Now, DateTimeOffset Until);
