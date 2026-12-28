using Microsoft.IdentityModel.Tokens;

namespace Billing.Integration.Tests.Support;

internal static class TestTokens
{
    public static SecurityTokenDescriptor Staff(string role = "billing.admin", DateTimeOffset? verifiedAt = null) =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing-admin",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.backoffice.web",
                ["act"] = new Dictionary<string, object> { ["sub"] = "elwark.backoffice.web" },
                ["acr"] = "elwark:passkey-uv",
                ["elwark:user_verified_at"] = (verifiedAt ?? DateTimeOffset.UtcNow).ToUnixTimeSeconds(),
                ["sub"] = "1234",
                ["sid"] = Guid.CreateVersion7().ToString("D"),
                ["scope"] = "billing.admin.read billing.admin.write",
                ["role"] = role
            }
        };

    public static SecurityTokenDescriptor AccountEvents() =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing-events",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.identity.api",
                ["sub"] = "elwark.identity.api",
                ["gty"] = "client_credentials",
                ["scope"] = "billing.account-events.receive"
            }
        };

    public static SecurityTokenDescriptor Machine() =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.identity.api",
                ["sub"] = "elwark.identity.api",
                ["gty"] = "client_credentials",
                ["scope"] = "billing.receipts.read"
            }
        };

    public static SecurityTokenDescriptor Product(string client = TestProducts.FolioClient) =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = client,
                ["sub"] = client,
                ["gty"] = "client_credentials",
                ["scope"] = "billing.checkout"
            }
        };

    public static SecurityTokenDescriptor Maintenance() =>
        new()
        {
            Issuer = BillingFactory.Issuer,
            Audience = "billing-maintenance",
            TokenType = "at+jwt",
            Claims = new Dictionary<string, object>
            {
                ["client_id"] = "elwark.billing.worker",
                ["sub"] = "elwark.billing.worker",
                ["gty"] = "client_credentials",
                ["scope"] = "billing.maintenance"
            }
        };
}
