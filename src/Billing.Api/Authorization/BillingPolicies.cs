namespace Billing.Api.Authorization;

internal static class BillingPolicies
{
    public const string AccountEvents = "billing.account-events.receive";
    public const string AccountEventsAudience = "billing-events";
    public const string ReadReceipts = "billing.receipts.read";
    public const string ReadOperations = "billing.admin.read";
    public const string WriteOperations = "billing.admin.write";
    public const string Maintenance = "billing.maintenance";
    public const string Checkout = "billing.checkout";
    public const string MachineAudience = "billing";
    public const string StaffAudience = "billing-admin";
    public const string MaintenanceAudience = "billing-maintenance";
    public const string AdminRole = "billing.admin";
    public const string ViewerRole = "billing.viewer";
}
