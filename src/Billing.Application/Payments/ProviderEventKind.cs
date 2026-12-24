namespace Billing.Application.Payments;

public enum ProviderEventKind
{
    Paid = 1,
    Declined = 2,
    Refunded = 3,
    ChargedBack = 4
}
