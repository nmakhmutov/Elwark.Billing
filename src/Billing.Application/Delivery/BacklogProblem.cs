using Billing.Domain;

namespace Billing.Application.Delivery;

internal sealed record BacklogProblem(ProductId ProductId, BacklogCondition Condition);
