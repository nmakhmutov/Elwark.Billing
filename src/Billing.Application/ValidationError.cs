namespace Billing.Application;

public sealed record ValidationError(string PropertyName, string ErrorCode);
